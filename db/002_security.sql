-- Fax Tracking System — Security & Permissions
-- Execute as root/DBA with the target database already selected (USE <db_name>;).
-- The 'admin'@'%' user must be created first by the installer or test setup with a chosen password.
-- No passwords are stored in this script.

-- Role assigned to every branch user.
-- Table access is denied; EXECUTE on stored procedures is granted in 003_branch_procs.sql.
CREATE ROLE IF NOT EXISTS fax_branch;

-- Explicit per-table grants for the office 'admin' user.
GRANT SELECT, INSERT, UPDATE, DELETE ON branches TO 'admin'@'%';
GRANT SELECT, INSERT, UPDATE, DELETE ON soldiers TO 'admin'@'%';
GRANT SELECT, INSERT, UPDATE, DELETE ON sources TO 'admin'@'%';
GRANT SELECT, INSERT, UPDATE, DELETE ON faxes TO 'admin'@'%';
GRANT SELECT, INSERT, UPDATE, DELETE ON fax_recipients TO 'admin'@'%';
GRANT SELECT, INSERT, UPDATE, DELETE ON fax_views TO 'admin'@'%';
GRANT SELECT, INSERT, UPDATE, DELETE ON presentations TO 'admin'@'%';
GRANT SELECT, INSERT, UPDATE, DELETE ON attachments TO 'admin'@'%';
GRANT SELECT, INSERT, UPDATE, DELETE ON attachment_chunks TO 'admin'@'%';
GRANT SELECT, INSERT, UPDATE, DELETE ON daily_counters TO 'admin'@'%';
GRANT SELECT, INSERT, UPDATE, DELETE ON templates TO 'admin'@'%';
GRANT SELECT, INSERT, UPDATE, DELETE ON settings TO 'admin'@'%';

-- audit_log is strictly append-only: NO UPDATE, NO DELETE.
GRANT SELECT, INSERT ON audit_log TO 'admin'@'%';

-- Allow admin to create, reset password, lock/unlock, and drop branch DB accounts.
GRANT CREATE USER ON *.* TO 'admin'@'%';
GRANT fax_branch TO 'admin'@'%' WITH ADMIN OPTION;

FLUSH PRIVILEGES;
