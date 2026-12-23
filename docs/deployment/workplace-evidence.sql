START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261221094000_AddWorkplaceEvidence') THEN
    ALTER TABLE "JobSourceListings" ADD "WorkplaceEvidenceJson" text;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261221094000_AddWorkplaceEvidence') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261221094000_AddWorkplaceEvidence', '10.0.16');
    END IF;
END $EF$;
COMMIT;

