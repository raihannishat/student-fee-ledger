using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FeeLedger.Api.Infrastructure.Migrations
{
    /// <summary>
    /// 1. The ledger is append-only in the database itself: UPDATE, DELETE and TRUNCATE on payments and
    ///    reversals raise an error, whoever runs them (the app, a script, or someone in psql).
    /// 2. A trigram index so "name contains" search stays fast as the student list grows.
    /// </summary>
    public partial class ImmutableLedgerAndSearchIndex : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                CREATE FUNCTION ledger_forbid_change() RETURNS trigger
                LANGUAGE plpgsql AS $$
                BEGIN
                    RAISE EXCEPTION 'Ledger rows in % cannot be changed or deleted; record a reversal instead', TG_TABLE_NAME
                        USING ERRCODE = 'restrict_violation';
                END;
                $$;

                CREATE TRIGGER payments_append_only
                    BEFORE UPDATE OR DELETE ON payments
                    FOR EACH ROW EXECUTE FUNCTION ledger_forbid_change();
                CREATE TRIGGER payments_no_truncate
                    BEFORE TRUNCATE ON payments
                    FOR EACH STATEMENT EXECUTE FUNCTION ledger_forbid_change();

                CREATE TRIGGER payment_reversals_append_only
                    BEFORE UPDATE OR DELETE ON payment_reversals
                    FOR EACH ROW EXECUTE FUNCTION ledger_forbid_change();
                CREATE TRIGGER payment_reversals_no_truncate
                    BEFORE TRUNCATE ON payment_reversals
                    FOR EACH STATEMENT EXECUTE FUNCTION ledger_forbid_change();
                """);

            migrationBuilder.Sql("""
                CREATE EXTENSION IF NOT EXISTS pg_trgm;
                CREATE INDEX ix_students_name_trgm ON students USING gin (name gin_trgm_ops);
                """);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP INDEX IF EXISTS ix_students_name_trgm;
                DROP TRIGGER IF EXISTS payments_append_only ON payments;
                DROP TRIGGER IF EXISTS payments_no_truncate ON payments;
                DROP TRIGGER IF EXISTS payment_reversals_append_only ON payment_reversals;
                DROP TRIGGER IF EXISTS payment_reversals_no_truncate ON payment_reversals;
                DROP FUNCTION IF EXISTS ledger_forbid_change();
                """);
        }
    }
}
