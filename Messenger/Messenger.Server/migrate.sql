CREATE TABLE IF NOT EXISTS "__EFMigrationsHistory" (
    "MigrationId" TEXT NOT NULL CONSTRAINT "PK___EFMigrationsHistory" PRIMARY KEY,
    "ProductVersion" TEXT NOT NULL
);

BEGIN TRANSACTION;

CREATE TABLE "Users" (
    "Id" INTEGER NOT NULL CONSTRAINT "PK_Users" PRIMARY KEY AUTOINCREMENT,
    "UserName" TEXT NOT NULL,
    "PasswordHash" TEXT NOT NULL,
    "PasswordSalt" TEXT NOT NULL,
    "CreatedAt" TEXT NOT NULL
);

CREATE TABLE "Messages" (
    "Id" INTEGER NOT NULL CONSTRAINT "PK_Messages" PRIMARY KEY AUTOINCREMENT,
    "Text" TEXT NOT NULL,
    "SentAt" TEXT NOT NULL,
    "SenderId" INTEGER NOT NULL,
    "RecipientId" INTEGER NULL,
    CONSTRAINT "FK_Messages_Users_RecipientId" FOREIGN KEY ("RecipientId") REFERENCES "Users" ("Id") ON DELETE RESTRICT,
    CONSTRAINT "FK_Messages_Users_SenderId" FOREIGN KEY ("SenderId") REFERENCES "Users" ("Id") ON DELETE CASCADE
);

CREATE INDEX "IX_Messages_RecipientId" ON "Messages" ("RecipientId");

CREATE INDEX "IX_Messages_SenderId" ON "Messages" ("SenderId");

CREATE UNIQUE INDEX "IX_Users_UserName" ON "Users" ("UserName");

INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20261219142445_InitialCreate', '8.0.22');

COMMIT;

BEGIN TRANSACTION;

ALTER TABLE "Users" ADD "LastSeenAt" TEXT NOT NULL DEFAULT '0001-01-01 00:00:00';

CREATE TABLE "Session" (
    "Id" INTEGER NOT NULL CONSTRAINT "PK_Session" PRIMARY KEY AUTOINCREMENT,
    "Token" TEXT NOT NULL,
    "UserId" INTEGER NOT NULL,
    "CreatedAt" TEXT NOT NULL,
    "ExpiresAt" TEXT NOT NULL,
    CONSTRAINT "FK_Session_Users_UserId" FOREIGN KEY ("UserId") REFERENCES "Users" ("Id") ON DELETE CASCADE
);

CREATE UNIQUE INDEX "IX_Session_Token" ON "Session" ("Token");

CREATE INDEX "IX_Session_UserId" ON "Session" ("UserId");

INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20261219142628_AddSessions', '8.0.22');

COMMIT;

BEGIN TRANSACTION;

ALTER TABLE "Messages" RENAME COLUMN "Text" TO "Body";

INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20261219143603_RenameTextToBody', '8.0.22');

COMMIT;

BEGIN TRANSACTION;

INSERT INTO "Users" ("Id", "CreatedAt", "LastSeenAt", "PasswordHash", "PasswordSalt", "UserName")
VALUES (1000, '2025-01-01 00:00:00', '2025-01-01 00:00:00', '!', '!', 'Test');
SELECT changes();


INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20261219150602_AddSystemUser', '8.0.22');

COMMIT;

