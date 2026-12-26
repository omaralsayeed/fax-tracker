-- Fax Tracking System — Schema v1
-- Target: MariaDB LTS x64 (utf8mb4, InnoDB)

CREATE TABLE IF NOT EXISTS branches (
    id INT AUTO_INCREMENT PRIMARY KEY,
    name VARCHAR(150) NOT NULL,
    db_username VARCHAR(32) NOT NULL,
    is_active TINYINT(1) NOT NULL DEFAULT 1,
    UNIQUE KEY uq_branches_name (name),
    UNIQUE KEY uq_branches_db_username (db_username)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

CREATE TABLE IF NOT EXISTS soldiers (
    id INT AUTO_INCREMENT PRIMARY KEY,
    branch_id INT NOT NULL,
    name VARCHAR(150) NOT NULL,
    mobile VARCHAR(32) NULL,
    discharge_date DATE NOT NULL,
    is_discharged TINYINT(1) NOT NULL DEFAULT 0,
    INDEX ix_soldiers_branch_active (branch_id, is_discharged),
    INDEX ix_soldiers_discharge (is_discharged, discharge_date),
    CONSTRAINT fk_soldiers_branch FOREIGN KEY (branch_id)
        REFERENCES branches (id) ON DELETE RESTRICT
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

CREATE TABLE IF NOT EXISTS sources (
    id INT AUTO_INCREMENT PRIMARY KEY,
    name VARCHAR(150) NOT NULL,
    UNIQUE KEY uq_sources_name (name)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

CREATE TABLE IF NOT EXISTS faxes (
    id INT AUTO_INCREMENT PRIMARY KEY,
    registry_no VARCHAR(32) NOT NULL,
    subject VARCHAR(500) NOT NULL,
    source_id INT NULL,
    source_name VARCHAR(150) NOT NULL,
    head_endorsement TEXT NULL,
    deputy_endorsement TEXT NULL,
    has_presentation TINYINT(1) NOT NULL DEFAULT 0,
    created_at DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
    is_archived TINYINT(1) NOT NULL DEFAULT 0,
    deleted_at DATETIME NULL,
    UNIQUE KEY uq_faxes_registry_no (registry_no),
    INDEX ix_faxes_created_at (created_at),
    INDEX ix_faxes_source_id (source_id),
    CONSTRAINT fk_faxes_source FOREIGN KEY (source_id)
        REFERENCES sources (id) ON DELETE SET NULL
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

CREATE TABLE IF NOT EXISTS fax_recipients (
    id BIGINT AUTO_INCREMENT PRIMARY KEY,
    fax_id INT NOT NULL,
    branch_id INT NOT NULL,
    received_at DATETIME NULL,
    receiver_soldier_id INT NULL,
    receiver_name VARCHAR(150) NULL,
    assigned_at DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
    UNIQUE KEY uq_fax_recipients_fax_branch (fax_id, branch_id),
    INDEX ix_fax_recipients_branch_fax (branch_id, fax_id),
    CONSTRAINT fk_fax_recipients_fax FOREIGN KEY (fax_id)
        REFERENCES faxes (id) ON DELETE CASCADE,
    CONSTRAINT fk_fax_recipients_branch FOREIGN KEY (branch_id)
        REFERENCES branches (id) ON DELETE RESTRICT,
    CONSTRAINT fk_fax_recipients_soldier FOREIGN KEY (receiver_soldier_id)
        REFERENCES soldiers (id) ON DELETE SET NULL
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

CREATE TABLE IF NOT EXISTS fax_views (
    fax_id INT NOT NULL,
    branch_id INT NOT NULL,
    first_seen_at DATETIME NOT NULL,
    last_seen_at DATETIME NOT NULL,
    PRIMARY KEY (fax_id, branch_id),
    CONSTRAINT fk_fax_views_fax FOREIGN KEY (fax_id)
        REFERENCES faxes (id) ON DELETE CASCADE,
    CONSTRAINT fk_fax_views_branch FOREIGN KEY (branch_id)
        REFERENCES branches (id) ON DELETE RESTRICT
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

CREATE TABLE IF NOT EXISTS presentations (
    fax_id INT NOT NULL PRIMARY KEY,
    presenter VARCHAR(150) NULL,
    scheduled_at DATETIME NOT NULL,
    notes TEXT NULL,
    presented_at DATETIME NULL,
    INDEX ix_presentations_presented_scheduled (presented_at, scheduled_at),
    CONSTRAINT fk_presentations_fax FOREIGN KEY (fax_id)
        REFERENCES faxes (id) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

CREATE TABLE IF NOT EXISTS attachments (
    id INT AUTO_INCREMENT PRIMARY KEY,
    fax_id INT NOT NULL,
    file_name VARCHAR(255) NOT NULL,
    type VARCHAR(50) NOT NULL,
    size BIGINT NOT NULL,
    INDEX ix_attachments_fax_id (fax_id),
    CONSTRAINT fk_attachments_fax FOREIGN KEY (fax_id)
        REFERENCES faxes (id) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

CREATE TABLE IF NOT EXISTS attachment_chunks (
    attachment_id INT NOT NULL,
    seq INT NOT NULL,
    data MEDIUMBLOB NOT NULL,
    PRIMARY KEY (attachment_id, seq),
    CONSTRAINT fk_attachment_chunks_attachment FOREIGN KEY (attachment_id)
        REFERENCES attachments (id) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

CREATE TABLE IF NOT EXISTS daily_counters (
    day DATE NOT NULL PRIMARY KEY,
    last_no INT NOT NULL
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

CREATE TABLE IF NOT EXISTS templates (
    `type` VARCHAR(32) NOT NULL PRIMARY KEY,
    `file` LONGBLOB NOT NULL,
    updated_at DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

CREATE TABLE IF NOT EXISTS settings (
    `key` VARCHAR(64) NOT NULL PRIMARY KEY,
    `value` LONGBLOB NOT NULL
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

CREATE TABLE IF NOT EXISTS audit_log (
    id BIGINT AUTO_INCREMENT PRIMARY KEY,
    at DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
    actor VARCHAR(128) NOT NULL,
    machine_name VARCHAR(128) NOT NULL,
    action VARCHAR(32) NOT NULL,
    entity VARCHAR(64) NOT NULL,
    entity_id INT NULL,
    details JSON NULL,
    INDEX ix_audit_log_at (at, id),
    INDEX ix_audit_log_action_at (action, at),
    INDEX ix_audit_log_actor_at (actor, at),
    INDEX ix_audit_log_entity (entity, entity_id)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;
