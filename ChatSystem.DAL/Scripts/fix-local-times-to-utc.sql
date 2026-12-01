-- One-time script: convert old local times (Palestine time) to UTC.
--
-- Before commit 7ad4262, Messages.CreatedAt, Chats.CreatedAt and Users.CreatedAt
-- were saved with DateTime.Now (Windows time zone "West Bank Standard Time",
-- including summer time). Since 7ad4262 the app saves DateTime.UtcNow and marks
-- every DateTime read from the database as UTC.
--
-- Run this script ONCE per database, before or right after deploying 7ad4262.
-- Running it a second time would shift the times again (by the UTC offset).
-- NULLs are skipped. Notifications, Medications, Readings and Alerts were
-- already UTC and are not touched.

USE ChatSystem;
GO

SET XACT_ABORT ON;
BEGIN TRANSACTION;

UPDATE Messages
SET CreatedAt = CONVERT(datetime2, CreatedAt AT TIME ZONE 'West Bank Standard Time' AT TIME ZONE 'UTC')
WHERE CreatedAt IS NOT NULL;

UPDATE Chats
SET CreatedAt = CONVERT(datetime2, CreatedAt AT TIME ZONE 'West Bank Standard Time' AT TIME ZONE 'UTC')
WHERE CreatedAt IS NOT NULL;

UPDATE Users
SET CreatedAt = CONVERT(datetime2, CreatedAt AT TIME ZONE 'West Bank Standard Time' AT TIME ZONE 'UTC')
WHERE CreatedAt IS NOT NULL;

COMMIT TRANSACTION;
GO
