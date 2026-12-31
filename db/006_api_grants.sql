-- Fax Tracking System — Least-Privilege API Service Account Grants
-- Create 'fax_api'@'%' (or 'fax_api'@'127.0.0.1' if restricting strictly to local socket/loopback) first with a chosen password.
-- No passwords are stored in this script.
-- Notice: NO CREATE USER, NO WITH ADMIN OPTION, NO UPDATE ON mysql.*.
-- audit_log remains strictly append-only (SELECT, INSERT only).
-- Ensure MariaDB binds to 127.0.0.1 (installer\my.ini) so port 3306 is never exposed on the LAN.

GRANT SELECT, INSERT, UPDATE, DELETE ON branches TO 'fax_api'@'%';
GRANT SELECT, INSERT, UPDATE, DELETE ON soldiers TO 'fax_api'@'%';
GRANT SELECT, INSERT, UPDATE, DELETE ON sources TO 'fax_api'@'%';
GRANT SELECT, INSERT, UPDATE, DELETE ON faxes TO 'fax_api'@'%';
GRANT SELECT, INSERT, UPDATE, DELETE ON fax_recipients TO 'fax_api'@'%';
GRANT SELECT, INSERT, UPDATE, DELETE ON fax_views TO 'fax_api'@'%';
GRANT SELECT, INSERT, UPDATE, DELETE ON presentations TO 'fax_api'@'%';
GRANT SELECT, INSERT, UPDATE, DELETE ON attachments TO 'fax_api'@'%';
GRANT SELECT, INSERT, UPDATE, DELETE ON attachment_chunks TO 'fax_api'@'%';
GRANT SELECT, INSERT, UPDATE, DELETE ON daily_counters TO 'fax_api'@'%';
GRANT SELECT, INSERT, UPDATE, DELETE ON templates TO 'fax_api'@'%';
GRANT SELECT, INSERT, UPDATE, DELETE ON settings TO 'fax_api'@'%';
GRANT SELECT, INSERT, UPDATE, DELETE ON app_users TO 'fax_api'@'%';
GRANT SELECT, INSERT, UPDATE, DELETE ON app_sessions TO 'fax_api'@'%';

-- audit_log is strictly append-only: NO UPDATE, NO DELETE.
GRANT SELECT, INSERT ON audit_log TO 'fax_api'@'%';

FLUSH PRIVILEGES;
