-- Run after a load test. Every query should return 0 rows.

-- 1. Receipt numbers per branch must be exactly 1..N with no gaps and no duplicates.
SELECT b.code, count(*) AS receipts, max(right(p.receipt_no, 7)::int) AS highest,
       count(DISTINCT p.receipt_no) AS distinct_receipts, c.last_sequence
FROM payments p
JOIN branches b ON b.id = p.branch_id
JOIN branch_receipt_counters c ON c.branch_id = b.id
GROUP BY b.code, c.last_sequence
HAVING count(*) <> max(right(p.receipt_no, 7)::int)
    OR count(*) <> count(DISTINCT p.receipt_no)
    OR count(*) <> c.last_sequence;

-- 2. No student has paid more than payable, and the stored total matches the ledger.
SELECT s.id, s.total_payable, s.total_paid
FROM students s
WHERE s.total_paid > s.total_payable
   OR s.total_paid <> COALESCE((SELECT sum(amount) FROM payments p WHERE p.student_id = s.id), 0)
                    - COALESCE((SELECT sum(r.amount) FROM payment_reversals r
                                JOIN payments p ON p.id = r.payment_id WHERE p.student_id = s.id), 0);
