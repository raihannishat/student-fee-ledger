using FeeLedger.Api.Domain;
using FeeLedger.IntegrationTests.Infrastructure;
using FluentAssertions;

namespace FeeLedger.IntegrationTests;

public class LedgerTests(ApiFixture api) : IClassFixture<ApiFixture>
{
    private HttpClient Client => api.Client;

    [Fact]
    public async Task Admission_calculates_course_wise_fee_discount_and_payable()
    {
        var branch = await Client.CreateBranch();
        var program = await Client.CreateProgram(500, 375);

        var student = await Client.Enroll(branch, program, discountPercent: 10);

        student.Long("totalFee").Should().Be(875);
        student.Long("totalDiscount").Should().Be(88); // 87.5 rounds half up
        student.Long("totalPayable").Should().Be(787);
        student.Long("due").Should().Be(787);
        student["courses"]!.AsArray().Select(c => c!["fee"]!.GetValue<long>()).Should().BeEquivalentTo([500L, 375L]);
    }

    [Fact]
    public async Task Changing_a_course_fee_does_not_change_existing_students()
    {
        var branch = await Client.CreateBranch();
        var program = await Client.CreateProgram(5000, 3000);
        var before = await Client.Enroll(branch, program, discountPercent: 15);

        var (status, _) = await Client.SendJsonAsync(HttpMethod.Patch, $"/courses/{program.CourseIds[0]}", new { fee = 9000 });
        status.Should().Be(200);

        var (_, after) = await Client.GetJsonAsync($"/students/{before.Id()}");
        after!.Long("totalFee").Should().Be(8000);
        after.Long("totalDiscount").Should().Be(1200);
        after.Long("totalPayable").Should().Be(6800);
        after!["courses"]![0]!["fee"]!.GetValue<long>().Should().Be(5000);

        var newcomer = await Client.Enroll(branch, program, discountPercent: 15);
        newcomer.Long("totalFee").Should().Be(12000);
    }

    [Fact]
    public async Task Payment_gets_a_branch_receipt_and_reduces_due()
    {
        var branch = await Client.CreateBranch();
        var student = await Client.Enroll(branch, await Client.CreateProgram(10000));

        var (status, body) = await Client.Pay(student.Id(), branch, 4000);

        status.Should().Be(201);
        body!["payment"]!["receiptNo"]!.GetValue<string>().Should().Be($"{branch.Code}0000001");
        body.Long("due").Should().Be(6000);
    }

    [Fact]
    public async Task Paying_more_than_due_is_rejected_and_uses_no_receipt_number()
    {
        var branch = await Client.CreateBranch();
        var student = await Client.Enroll(branch, await Client.CreateProgram(1000));

        (await Client.Pay(student.Id(), branch, 600)).Status.Should().Be(201);
        var (status, error) = await Client.Pay(student.Id(), branch, 401);
        status.Should().Be(422);
        error!["code"]!.GetValue<string>().Should().Be("AMOUNT_EXCEEDS_DUE");
        error.Long("due").Should().Be(400);

        var (_, ok) = await Client.Pay(student.Id(), branch, 400);
        ok!["payment"]!["receiptNo"]!.GetValue<string>().Should().Be($"{branch.Code}0000002");
        ok.Long("due").Should().Be(0);

        (await Client.Pay(student.Id(), branch, 1)).Status.Should().Be(422);
    }

    [Fact]
    public async Task Student_can_pay_at_any_branch()
    {
        var home = await Client.CreateBranch();
        var other = await Client.CreateBranch();
        var student = await Client.Enroll(home, await Client.CreateProgram(1000));

        var (_, body) = await Client.Pay(student.Id(), other, 100);

        body!["payment"]!["receiptNo"]!.GetValue<string>().Should().StartWith(other.Code.ToString());
    }

    [Fact]
    public async Task Reversal_restores_due_only_once_and_receipt_numbers_are_never_reused()
    {
        var branch = await Client.CreateBranch();
        var student = await Client.Enroll(branch, await Client.CreateProgram(1000));
        var (_, paid) = await Client.Pay(student.Id(), branch, 700);
        var paymentId = paid!["payment"]!.Id();

        var (status, reversed) = await Client.Reverse(paymentId, "Taken from wrong student");
        status.Should().Be(201);
        reversed.Long("due").Should().Be(1000);
        reversed!["reversal"]!["receiptNo"]!.GetValue<string>().Should().Be($"{branch.Code}0000001");

        var (again, error) = await Client.Reverse(paymentId);
        again.Should().Be(409);
        error!["code"]!.GetValue<string>().Should().Be("ALREADY_REVERSED");

        var (_, next) = await Client.Pay(student.Id(), branch, 1000);
        next!["payment"]!["receiptNo"]!.GetValue<string>().Should().Be($"{branch.Code}0000002");

        var (_, detail) = await Client.GetJsonAsync($"/students/{student.Id()}");
        detail.Long("totalPaid").Should().Be(1000);
        detail!["payments"]!.AsArray().Should().HaveCount(2);
        detail["payments"]![0]!["reversal"]!["reason"]!.GetValue<string>().Should().Be("Taken from wrong student");
    }

    [Fact]
    public async Task Reversal_requires_a_reason()
    {
        var branch = await Client.CreateBranch();
        var student = await Client.Enroll(branch, await Client.CreateProgram(1000));
        var (_, paid) = await Client.Pay(student.Id(), branch, 100);

        var (status, error) = await Client.Reverse(paid!["payment"]!.Id(), reason: "  ");

        status.Should().Be(400);
        error!["errors"]!.AsObject().Should().ContainKey("reason");
    }

    [Fact]
    public async Task Same_idempotency_key_returns_the_first_payment()
    {
        var branch = await Client.CreateBranch();
        var student = await Client.Enroll(branch, await Client.CreateProgram(1000));
        var key = Uuid7.NewGuid().ToString();

        var (first, a) = await Client.Pay(student.Id(), branch, 300, key);
        var (second, b) = await Client.Pay(student.Id(), branch, 300, key);
        var (different, c) = await Client.Pay(student.Id(), branch, 500, key);

        first.Should().Be(201);
        second.Should().Be(200);
        b!["payment"]!.Id().Should().Be(a!["payment"]!.Id());
        b.Long("due").Should().Be(700);
        different.Should().Be(422);
        c!["code"]!.GetValue<string>().Should().Be("IDEMPOTENCY_KEY_REUSED");
    }

    [Fact]
    public async Task Received_time_must_be_today_and_not_in_the_future()
    {
        var branch = await Client.CreateBranch();
        var student = await Client.Enroll(branch, await Client.CreateProgram(1000));
        var now = api.Clock.GetUtcNow();

        (await Client.Pay(student.Id(), branch, 10, receivedAt: now.AddMinutes(10))).Status.Should().Be(400);
        (await Client.Pay(student.Id(), branch, 10, receivedAt: now.AddDays(-1))).Status.Should().Be(400);

        var (status, body) = await Client.Pay(student.Id(), branch, 10, receivedAt: now.AddSeconds(-5));
        status.Should().Be(201);
        DateTimeOffset.Parse(body!["payment"]!["receivedAt"]!.GetValue<string>())
            .Should().BeCloseTo(now.AddSeconds(-5), TimeSpan.FromMilliseconds(1));
    }

    [Theory]
    [InlineData("mobile", "12345")]
    [InlineData("discountPercent", "12.345")]
    [InlineData("discountPercent", "101")]
    public async Task Invalid_admission_is_rejected(string field, string value)
    {
        var branch = await Client.CreateBranch();
        var program = await Client.CreateProgram(1000);
        var body = new Dictionary<string, object?>
        {
            ["name"] = "Someone",
            ["mobile"] = TestData.NewMobile(),
            ["branchId"] = branch.Id,
            ["programId"] = program.Id,
            ["courseIds"] = program.CourseIds,
            ["discountPercent"] = 0m
        };
        body[field] = field == "discountPercent" ? decimal.Parse(value) : value;

        var (status, error) = await Client.PostJsonAsync("/students", body);

        status.Should().Be(400);
        error!["errors"]!.AsObject().Should().ContainKey(field);
    }

    [Fact]
    public async Task Courses_must_belong_to_the_selected_program()
    {
        var branch = await Client.CreateBranch();
        var program = await Client.CreateProgram(1000);
        var other = await Client.CreateProgram(2000);

        var (status, _) = await Client.PostJsonAsync("/students", new
        {
            name = "X",
            mobile = TestData.NewMobile(),
            branchId = branch.Id,
            programId = program.Id,
            courseIds = new[] { other.CourseIds[0] },
            discountPercent = 0
        });

        status.Should().Be(400);
    }

    [Fact]
    public async Task Students_can_be_searched_by_name_or_mobile()
    {
        var branch = await Client.CreateBranch();
        var program = await Client.CreateProgram(1000);
        var mobile = TestData.NewMobile();
        var name = $"Karim {Uuid7.NewGuid():N}"[..20];
        await Client.PostJsonAsync("/students", new
        {
            name,
            mobile,
            branchId = branch.Id,
            programId = program.Id,
            courseIds = program.CourseIds,
            discountPercent = 0
        });

        var (_, byName) = await Client.GetJsonAsync($"/students?search={Uri.EscapeDataString(name[6..14])}");
        var (_, byMobile) = await Client.GetJsonAsync($"/students?search={mobile[3..]}");

        byName!["items"]!.AsArray().Select(i => i!["mobile"]!.GetValue<string>()).Should().Contain(mobile);
        byMobile!["items"]!.AsArray().Should().ContainSingle()
            .Which!["due"]!.GetValue<long>().Should().Be(1000);
    }
}
