-- =====================================================================
-- Live database update, 16 Dec 2026: the same changes as the EF Core migrations
--   20261215063000_NormalizeCustomerEmails
--   20261216080000_AddCashPayments
-- for running in the Neon SQL Editor (no dotnet-ef needed). Take a Neon backup branch first.
-- Safe to run once: it stops (and changes nothing) if a migration is already recorded.
-- If step 1 fails on IX_Customers_Email, two customers differ only by the case of their email:
-- merge them, then run the script again.
-- =====================================================================
BEGIN;

DO $$
BEGIN
  IF EXISTS (SELECT 1 FROM "__EFMigrationsHistory"
             WHERE "MigrationId" IN ('20261215063000_NormalizeCustomerEmails', '20261216080000_AddCashPayments')) THEN
    RAISE EXCEPTION 'Already applied (found in __EFMigrationsHistory); nothing changed.';
  END IF;
END $$;

-- 1. NormalizeCustomerEmails
UPDATE "Customers" SET "Email" = lower(btrim("Email")) WHERE "Email" <> lower(btrim("Email"));
CREATE UNIQUE INDEX "IX_Customers_Email_Lower" ON "Customers" (lower("Email"));
INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20261215063000_NormalizeCustomerEmails', '10.0.11');

-- 2. AddCashPayments
ALTER TABLE "Bookings" ADD "PaymentMethod" character varying(20);
ALTER TABLE "Bookings" ADD "PaymentNote" character varying(500);
ALTER TABLE "Bookings" ADD "PaymentRecordedBy" character varying(100);
UPDATE "Bookings" SET "PaymentMethod" = 'Razorpay' WHERE "PaymentStatus" = 'Paid' AND "PaymentId" IS NOT NULL;
INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20261216080000_AddCashPayments', '10.0.11');

COMMIT;

-- Check: expect 2 rows, and 0 for the last query
SELECT "MigrationId" FROM "__EFMigrationsHistory" ORDER BY "MigrationId" DESC LIMIT 2;
SELECT count(*) AS mixed_case_emails FROM "Customers" WHERE "Email" <> lower("Email");
