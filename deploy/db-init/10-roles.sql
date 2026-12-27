-- Database roles (docs/SECURITY-CONCEPT.md ch. 2.3). Runs once as the image's superuser on an empty data volume
-- (/docker-entrypoint-initdb.d) and is idempotent. Plain SQL without psql meta commands, so that the tests can run it
-- with Npgsql (tests/FamilyHome.Server.Tests/DatabaseRoleTests.cs). Passwords are set by 20-role-passwords.sh.
--   familyhome_migrator  owns the schema; the only role with DDL rights (one-shot "migrate" command)
--   familyhome_app       DML only (the server); may not change or delete audit entries (DatabaseMigrator)

DO $$
BEGIN
  IF NOT EXISTS (SELECT FROM pg_roles WHERE rolname = 'familyhome_migrator') THEN
    CREATE ROLE familyhome_migrator LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOINHERIT NOREPLICATION NOBYPASSRLS;
  END IF;
  IF NOT EXISTS (SELECT FROM pg_roles WHERE rolname = 'familyhome_app') THEN
    CREATE ROLE familyhome_app LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOINHERIT NOREPLICATION NOBYPASSRLS;
  END IF;
END
$$;

DO $$
BEGIN
  EXECUTE format('REVOKE ALL ON DATABASE %I FROM PUBLIC', current_database());
  EXECUTE format('GRANT CONNECT ON DATABASE %I TO familyhome_migrator, familyhome_app', current_database());
END
$$;

ALTER SCHEMA public OWNER TO familyhome_migrator;
REVOKE ALL ON SCHEMA public FROM PUBLIC;
GRANT USAGE ON SCHEMA public TO familyhome_app;

-- Objects the migrator creates later are usable by the app, but only for DML
ALTER DEFAULT PRIVILEGES FOR ROLE familyhome_migrator IN SCHEMA public
  GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO familyhome_app;
ALTER DEFAULT PRIVILEGES FOR ROLE familyhome_migrator IN SCHEMA public
  GRANT USAGE, SELECT ON SEQUENCES TO familyhome_app;
