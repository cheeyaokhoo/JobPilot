START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261221060315_AddDiscoveryScheduleSlots') THEN
    CREATE TABLE "DiscoveryScheduleSlots" (
        "SlotUtc" timestamp with time zone NOT NULL,
        "ClaimedUtc" timestamp with time zone NOT NULL,
        "FinishedUtc" timestamp with time zone,
        "Status" text NOT NULL,
        "Eligible" integer NOT NULL,
        "Skipped" integer NOT NULL,
        CONSTRAINT "PK_DiscoveryScheduleSlots" PRIMARY KEY ("SlotUtc")
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261221060315_AddDiscoveryScheduleSlots') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261221060315_AddDiscoveryScheduleSlots', '10.0.16');
    END IF;
END $EF$;
COMMIT;

