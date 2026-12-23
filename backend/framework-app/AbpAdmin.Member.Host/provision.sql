\set ON_ERROR_STOP on
\getenv member_user MEMBER_DB_USER
\getenv member_password MEMBER_DB_PASSWORD
\getenv member_tenant MEMBER_TENANT
BEGIN;
SELECT set_config('members.login', :'member_user', true) IS NOT NULL,
       set_config('members.password', :'member_password', true) IS NOT NULL,
       set_config('members.tenant', :'member_tenant', true) IS NOT NULL;
DO $setup$
DECLARE
    login_name text := current_setting('members.login');
    secret text := current_setting('members.password');
    scope_id uuid := nullif(current_setting('members.tenant'), 'Host')::uuid;
    predicate text := format('"TenantId" IS NOT DISTINCT FROM %L::uuid', scope_id);
BEGIN
    IF login_name !~ '^abp_member(_[a-z0-9]+)?$' OR length(login_name) > 60 OR length(secret) < 20 THEN
        RAISE EXCEPTION 'Use a dedicated abp_member[_site] login and at least 20 password characters';
    END IF;
    IF scope_id IS NOT NULL AND NOT EXISTS (SELECT FROM public."AbpTenants" WHERE "Id" = scope_id AND NOT "IsDeleted") THEN
        RAISE EXCEPTION 'Unknown member tenant';
    END IF;
    IF NOT EXISTS (SELECT FROM pg_roles WHERE rolname = login_name) THEN
        EXECUTE format('CREATE ROLE %I LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOINHERIT PASSWORD %L', login_name, secret);
        EXECUTE format('CREATE SCHEMA %I', login_name);
    ELSE
        IF NOT EXISTS (SELECT FROM pg_namespace WHERE nspname = login_name AND nspowner = current_user::regrole)
            OR NOT EXISTS (SELECT FROM pg_class WHERE relnamespace = login_name::regnamespace AND relname = 'MemberScope')
            OR EXISTS (SELECT FROM pg_roles WHERE rolname = login_name AND
                       (rolsuper OR rolcreatedb OR rolcreaterole OR rolreplication OR rolbypassrls))
            OR EXISTS (SELECT FROM pg_auth_members WHERE member = login_name::regrole) THEN
            RAISE EXCEPTION 'Existing login or schema was not exclusively provisioned for this member site';
        END IF;
        IF EXISTS (SELECT FROM pg_namespace WHERE nspname = login_name) THEN
            DECLARE same_scope boolean;
            BEGIN
                EXECUTE format('SELECT "TenantId" IS NOT DISTINCT FROM %L::uuid FROM %I."MemberScope"', scope_id, login_name)
                    INTO same_scope;
                IF same_scope IS NOT TRUE THEN RAISE EXCEPTION 'Use a new login for a different tenant'; END IF;
            END;
        END IF;
    END IF;

    EXECUTE format('CREATE OR REPLACE VIEW %I."MemberScope" AS
        SELECT %L::uuid AS "TenantId", (%L::uuid IS NULL OR EXISTS (
            SELECT FROM public."AbpTenants" WHERE "Id" = %L::uuid AND NOT "IsDeleted"
            AND ("ActivationState" = 0 OR ("ActivationState" = 1 AND ("ActivationEndDate" IS NULL
               OR "ActivationEndDate" >= now() AT TIME ZONE ''UTC''))))) AS "Enabled"',
        login_name, scope_id, scope_id, scope_id);
    EXECUTE format('CREATE OR REPLACE VIEW %I."AppMembers" WITH (security_barrier) AS
        SELECT "Id","TenantId","Email","NormalizedEmail","Nickname","IsEnabled","CreationTime","Version"
        FROM public."AppMembers" WHERE %s WITH CHECK OPTION', login_name, predicate);
    EXECUTE format('CREATE OR REPLACE VIEW %I."AppMemberLinkChallenges" WITH (security_barrier) AS
        SELECT "Id","TenantId","Digest","MemberVersion","ExpiresAt"
        FROM public."AppMemberLinkChallenges" WHERE %s AND "Id" IN (SELECT "Id" FROM %I."AppMembers")
        WITH CHECK OPTION', login_name, predicate, login_name);
    EXECUTE format('CREATE OR REPLACE VIEW %I."AppMemberCredentials" WITH (security_barrier) AS
        SELECT "MemberId","PasswordHash","FailedCount","LockoutUntil"
        FROM public."AppMemberCredentials" WHERE "MemberId" IN (SELECT "Id" FROM %I."AppMembers")
        WITH CHECK OPTION', login_name, login_name);
    EXECUTE format('CREATE OR REPLACE VIEW %I."AppMemberSessions" WITH (security_barrier) AS
        SELECT "Id","MemberId","MemberVersion","ExpiresAt"
        FROM public."AppMemberSessions" WHERE "MemberId" IN (SELECT "Id" FROM %I."AppMembers")
        WITH CHECK OPTION', login_name, login_name);
    EXECUTE format('GRANT USAGE ON SCHEMA %I TO %I', login_name, login_name);
    EXECUTE format('GRANT SELECT ON %I."MemberScope" TO %I', login_name, login_name);
    EXECUTE format('GRANT SELECT, INSERT ON %I."AppMembers" TO %I', login_name, login_name);
    EXECUTE format('GRANT SELECT, INSERT, UPDATE ("PasswordHash","FailedCount","LockoutUntil")
        ON %I."AppMemberCredentials" TO %I', login_name, login_name);
    EXECUTE format('GRANT SELECT, INSERT, DELETE ON %I."AppMemberSessions", %I."AppMemberLinkChallenges"
        TO %I', login_name, login_name, login_name);
END
$setup$;
COMMIT;
