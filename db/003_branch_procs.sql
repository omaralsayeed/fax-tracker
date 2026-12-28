-- Fax Tracking System — Branch Stored Procedures
-- All procedures run with SQL SECURITY DEFINER and identify the caller via USER().
-- Branch users receive EXECUTE on these procedures only (via the fax_branch role).
-- Execute as root/DBA with the target database selected (USE <db_name>;).

DELIMITER $$

DROP PROCEDURE IF EXISTS sp_branch_login$$
CREATE PROCEDURE sp_branch_login(IN p_machine_name VARCHAR(128))
SQL SECURITY DEFINER
BEGIN
    DECLARE v_username VARCHAR(128);
    DECLARE v_branch_id INT DEFAULT 0;
    DECLARE v_branch_name VARCHAR(150);
    DECLARE v_schema_version INT DEFAULT 0;

    SET v_username = SUBSTRING_INDEX(USER(), '@', 1);

    SELECT COALESCE((
        SELECT id FROM branches
        WHERE db_username = v_username AND is_active = 1
        LIMIT 1
    ), 0) INTO v_branch_id;

    IF v_branch_id = 0 THEN
        SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'الحساب معطل أو غير مصرح له';
    END IF;

    SELECT name INTO v_branch_name FROM branches WHERE id = v_branch_id;

    SELECT COALESCE((
        SELECT CAST(CONVERT(`value` USING utf8mb4) AS UNSIGNED)
        FROM settings
        WHERE `key` = 'schema_version'
        LIMIT 1
    ), 0) INTO v_schema_version;

    INSERT INTO audit_log (at, actor, machine_name, action, entity, entity_id, details)
    VALUES (
        NOW(),
        v_username,
        COALESCE(NULLIF(TRIM(p_machine_name), ''), 'unknown'),
        'Login',
        'branch',
        v_branch_id,
        JSON_OBJECT('branch_name', v_branch_name)
    );

    SELECT
        id AS Id,
        name AS Name,
        db_username AS DbUsername,
        is_active AS IsActive,
        v_schema_version AS SchemaVersion
    FROM branches
    WHERE id = v_branch_id;
END$$

DROP PROCEDURE IF EXISTS sp_branch_server_now$$
CREATE PROCEDURE sp_branch_server_now()
SQL SECURITY DEFINER
BEGIN
    DECLARE v_username VARCHAR(128);
    DECLARE v_branch_id INT DEFAULT 0;

    SET v_username = SUBSTRING_INDEX(USER(), '@', 1);
    SELECT COALESCE((
        SELECT id FROM branches
        WHERE db_username = v_username AND is_active = 1
        LIMIT 1
    ), 0) INTO v_branch_id;

    IF v_branch_id = 0 THEN
        SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'الحساب معطل أو غير مصرح له';
    END IF;

    SELECT NOW();
END$$

DROP PROCEDURE IF EXISTS sp_branch_list_soldiers$$
CREATE PROCEDURE sp_branch_list_soldiers()
SQL SECURITY DEFINER
BEGIN
    DECLARE v_username VARCHAR(128);
    DECLARE v_branch_id INT DEFAULT 0;

    SET v_username = SUBSTRING_INDEX(USER(), '@', 1);
    SELECT COALESCE((
        SELECT id FROM branches
        WHERE db_username = v_username AND is_active = 1
        LIMIT 1
    ), 0) INTO v_branch_id;

    IF v_branch_id = 0 THEN
        SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'الحساب معطل أو غير مصرح له';
    END IF;

    SELECT
        id AS Id,
        branch_id AS BranchId,
        name AS Name,
        mobile AS Mobile,
        discharge_date AS DischargeDate,
        is_discharged AS IsDischarged
    FROM soldiers
    WHERE branch_id = v_branch_id
      AND is_discharged = 0
    ORDER BY name;
END$$

DROP PROCEDURE IF EXISTS sp_branch_list_faxes$$
CREATE PROCEDURE sp_branch_list_faxes(
    IN p_text VARCHAR(500),
    IN p_from DATE,
    IN p_to DATE,
    IN p_branch_ids_csv TEXT,
    IN p_source_ids_csv TEXT,
    IN p_delivered TINYINT(1),
    IN p_seen TINYINT(1),
    IN p_has_presentation TINYINT(1),
    IN p_include_others TINYINT(1),
    IN p_presentations_only TINYINT(1),
    IN p_page INT
)
SQL SECURITY DEFINER
BEGIN
    DECLARE v_username VARCHAR(128);
    DECLARE v_branch_id INT DEFAULT 0;
    DECLARE v_pattern VARCHAR(1024) DEFAULT NULL;
    DECLARE v_page INT;
    DECLARE v_offset INT;

    SET v_username = SUBSTRING_INDEX(USER(), '@', 1);
    SELECT COALESCE((
        SELECT id FROM branches
        WHERE db_username = v_username AND is_active = 1
        LIMIT 1
    ), 0) INTO v_branch_id;

    IF v_branch_id = 0 THEN
        SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'الحساب معطل أو غير مصرح له';
    END IF;

    SET v_page = IF(p_page IS NULL OR p_page < 1, 1, p_page);
    SET v_offset = (v_page - 1) * 50;

    IF p_text IS NOT NULL AND TRIM(p_text) <> '' THEN
        SET v_pattern = CONCAT(
            '%',
            REPLACE(REPLACE(REPLACE(TRIM(p_text), '!', '!!'), '%', '!%'), '_', '!_'),
            '%'
        );
    END IF;

    SELECT COUNT(*)
    FROM faxes f
    WHERE f.deleted_at IS NULL
      AND (p_include_others = 1 OR EXISTS (
          SELECT 1 FROM fax_recipients own_r
          WHERE own_r.fax_id = f.id AND own_r.branch_id = v_branch_id
      ))
      AND (p_presentations_only = 0 OR f.has_presentation = 1)
      AND (v_pattern IS NULL OR f.subject LIKE v_pattern ESCAPE '!' OR f.registry_no LIKE v_pattern ESCAPE '!')
      AND (p_from IS NULL OR f.created_at >= p_from)
      AND (p_to IS NULL OR f.created_at < DATE_ADD(p_to, INTERVAL 1 DAY))
      AND (p_branch_ids_csv IS NULL OR p_branch_ids_csv = '' OR EXISTS (
          SELECT 1 FROM fax_recipients bf
          WHERE bf.fax_id = f.id AND FIND_IN_SET(bf.branch_id, p_branch_ids_csv) > 0
      ))
      AND (p_source_ids_csv IS NULL OR p_source_ids_csv = '' OR (
          f.source_id IS NOT NULL AND FIND_IN_SET(f.source_id, p_source_ids_csv) > 0
      ))
      AND (p_has_presentation IS NULL OR f.has_presentation = p_has_presentation)
      AND (p_delivered IS NULL OR (
          (p_delivered = 1 AND EXISTS (
              SELECT 1 FROM fax_recipients dr
              WHERE dr.fax_id = f.id AND dr.branch_id = v_branch_id AND dr.received_at IS NOT NULL
          ))
          OR
          (p_delivered = 0 AND EXISTS (
              SELECT 1 FROM fax_recipients dr
              WHERE dr.fax_id = f.id AND dr.branch_id = v_branch_id AND dr.received_at IS NULL
          ))
      ))
      AND (p_seen IS NULL OR (
          (p_seen = 1 AND EXISTS (
              SELECT 1 FROM fax_views sv
              WHERE sv.fax_id = f.id AND sv.branch_id = v_branch_id
          ))
          OR
          (p_seen = 0 AND NOT EXISTS (
              SELECT 1 FROM fax_views sv
              WHERE sv.fax_id = f.id AND sv.branch_id = v_branch_id
          ))
      ));

    SELECT
        f.id AS Id,
        f.registry_no AS RegistryNo,
        f.subject AS Subject,
        f.source_name AS SourceName,
        COALESCE(GROUP_CONCAT(b.name ORDER BY b.name SEPARATOR '، '), '') AS BranchNames,
        COUNT(DISTINCT CASE WHEN fr.received_at IS NOT NULL THEN fr.branch_id END) AS DeliveredCount,
        COUNT(DISTINCT fv.branch_id) AS SeenCount,
        COUNT(DISTINCT fr.branch_id) AS RecipientCount,
        p.scheduled_at AS ScheduledAt,
        p.presented_at AS PresentedAt,
        f.created_at AS CreatedAt
    FROM faxes f
    LEFT JOIN fax_recipients fr ON fr.fax_id = f.id
    LEFT JOIN branches b ON b.id = fr.branch_id
    LEFT JOIN fax_views fv ON fv.fax_id = fr.fax_id AND fv.branch_id = fr.branch_id
    LEFT JOIN presentations p ON p.fax_id = f.id
    WHERE f.deleted_at IS NULL
      AND (p_include_others = 1 OR EXISTS (
          SELECT 1 FROM fax_recipients own_r
          WHERE own_r.fax_id = f.id AND own_r.branch_id = v_branch_id
      ))
      AND (p_presentations_only = 0 OR f.has_presentation = 1)
      AND (v_pattern IS NULL OR f.subject LIKE v_pattern ESCAPE '!' OR f.registry_no LIKE v_pattern ESCAPE '!')
      AND (p_from IS NULL OR f.created_at >= p_from)
      AND (p_to IS NULL OR f.created_at < DATE_ADD(p_to, INTERVAL 1 DAY))
      AND (p_branch_ids_csv IS NULL OR p_branch_ids_csv = '' OR EXISTS (
          SELECT 1 FROM fax_recipients bf
          WHERE bf.fax_id = f.id AND FIND_IN_SET(bf.branch_id, p_branch_ids_csv) > 0
      ))
      AND (p_source_ids_csv IS NULL OR p_source_ids_csv = '' OR (
          f.source_id IS NOT NULL AND FIND_IN_SET(f.source_id, p_source_ids_csv) > 0
      ))
      AND (p_has_presentation IS NULL OR f.has_presentation = p_has_presentation)
      AND (p_delivered IS NULL OR (
          (p_delivered = 1 AND EXISTS (
              SELECT 1 FROM fax_recipients dr
              WHERE dr.fax_id = f.id AND dr.branch_id = v_branch_id AND dr.received_at IS NOT NULL
          ))
          OR
          (p_delivered = 0 AND EXISTS (
              SELECT 1 FROM fax_recipients dr
              WHERE dr.fax_id = f.id AND dr.branch_id = v_branch_id AND dr.received_at IS NULL
          ))
      ))
      AND (p_seen IS NULL OR (
          (p_seen = 1 AND EXISTS (
              SELECT 1 FROM fax_views sv
              WHERE sv.fax_id = f.id AND sv.branch_id = v_branch_id
          ))
          OR
          (p_seen = 0 AND NOT EXISTS (
              SELECT 1 FROM fax_views sv
              WHERE sv.fax_id = f.id AND sv.branch_id = v_branch_id
          ))
      ))
    GROUP BY f.id, f.registry_no, f.subject, f.source_name, p.scheduled_at, p.presented_at, f.created_at
    ORDER BY f.created_at DESC, f.id DESC
    LIMIT 50 OFFSET v_offset;
END$$

DROP PROCEDURE IF EXISTS sp_branch_get_fax$$
CREATE PROCEDURE sp_branch_get_fax(IN p_fax_id INT, IN p_machine_name VARCHAR(128))
SQL SECURITY DEFINER
BEGIN
    DECLARE v_username VARCHAR(128);
    DECLARE v_branch_id INT DEFAULT 0;
    DECLARE v_registry_no VARCHAR(32) DEFAULT NULL;
    DECLARE v_already_seen INT DEFAULT 0;

    DECLARE EXIT HANDLER FOR SQLEXCEPTION
    BEGIN
        ROLLBACK;
        RESIGNAL;
    END;

    SET v_username = SUBSTRING_INDEX(USER(), '@', 1);
    SELECT COALESCE((
        SELECT id FROM branches
        WHERE db_username = v_username AND is_active = 1
        LIMIT 1
    ), 0) INTO v_branch_id;

    IF v_branch_id = 0 THEN
        SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'الحساب معطل أو غير مصرح له';
    END IF;

    SELECT (
        SELECT registry_no FROM faxes
        WHERE id = p_fax_id AND deleted_at IS NULL
        LIMIT 1
    ) INTO v_registry_no;

    IF v_registry_no IS NOT NULL THEN
        START TRANSACTION;

        SELECT COUNT(*) INTO v_already_seen
        FROM fax_views
        WHERE fax_id = p_fax_id AND branch_id = v_branch_id
        FOR UPDATE;

        IF v_already_seen = 0 THEN
            INSERT INTO fax_views (fax_id, branch_id, first_seen_at, last_seen_at)
            VALUES (p_fax_id, v_branch_id, NOW(), NOW());

            INSERT INTO audit_log (at, actor, machine_name, action, entity, entity_id, details)
            VALUES (
                NOW(),
                v_username,
                COALESCE(NULLIF(TRIM(p_machine_name), ''), 'unknown'),
                'FirstView',
                'fax',
                p_fax_id,
                JSON_OBJECT('registry_no', v_registry_no, 'branch_id', v_branch_id)
            );
        ELSE
            UPDATE fax_views
            SET last_seen_at = NOW()
            WHERE fax_id = p_fax_id AND branch_id = v_branch_id;
        END IF;

        COMMIT;
    END IF;

    SELECT
        id AS Id,
        registry_no AS RegistryNo,
        subject AS Subject,
        source_id AS SourceId,
        source_name AS SourceName,
        head_endorsement AS HeadEndorsement,
        deputy_endorsement AS DeputyEndorsement,
        has_presentation AS HasPresentation,
        created_at AS CreatedAt,
        is_archived AS IsArchived,
        deleted_at AS DeletedAt
    FROM faxes
    WHERE id = p_fax_id AND deleted_at IS NULL;

    SELECT
        p.presenter AS Presenter,
        p.scheduled_at AS ScheduledAt,
        p.notes AS Notes,
        p.presented_at AS PresentedAt
    FROM presentations p
    INNER JOIN faxes f ON f.id = p.fax_id
    WHERE p.fax_id = p_fax_id AND f.deleted_at IS NULL;

    SELECT
        fr.id AS Id,
        fr.fax_id AS FaxId,
        fr.branch_id AS BranchId,
        b.name AS BranchName,
        fr.received_at AS ReceivedAt,
        fr.receiver_soldier_id AS ReceiverSoldierId,
        fr.receiver_name AS ReceiverName,
        fr.assigned_at AS AssignedAt,
        fv.first_seen_at AS FirstSeenAt,
        fv.last_seen_at AS LastSeenAt
    FROM fax_recipients fr
    INNER JOIN faxes f ON f.id = fr.fax_id
    INNER JOIN branches b ON b.id = fr.branch_id
    LEFT JOIN fax_views fv ON fv.fax_id = fr.fax_id AND fv.branch_id = fr.branch_id
    WHERE fr.fax_id = p_fax_id AND f.deleted_at IS NULL
    ORDER BY b.name;

    SELECT
        a.id AS Id,
        a.fax_id AS FaxId,
        a.file_name AS FileName,
        a.type AS Type,
        a.size AS Size
    FROM attachments a
    INNER JOIN faxes f ON f.id = a.fax_id
    WHERE a.fax_id = p_fax_id AND f.deleted_at IS NULL
    ORDER BY a.id;
END$$

DROP PROCEDURE IF EXISTS sp_branch_read_chunk$$
CREATE PROCEDURE sp_branch_read_chunk(IN p_attachment_id INT, IN p_seq INT)
SQL SECURITY DEFINER
BEGIN
    DECLARE v_username VARCHAR(128);
    DECLARE v_branch_id INT DEFAULT 0;

    SET v_username = SUBSTRING_INDEX(USER(), '@', 1);
    SELECT COALESCE((
        SELECT id FROM branches
        WHERE db_username = v_username AND is_active = 1
        LIMIT 1
    ), 0) INTO v_branch_id;

    IF v_branch_id = 0 THEN
        SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'الحساب معطل أو غير مصرح له';
    END IF;

    SELECT c.data
    FROM attachment_chunks c
    INNER JOIN attachments a ON a.id = c.attachment_id
    INNER JOIN faxes f ON f.id = a.fax_id
    WHERE c.attachment_id = p_attachment_id
      AND c.seq = p_seq
      AND f.deleted_at IS NULL;
END$$

DROP PROCEDURE IF EXISTS sp_branch_deliver$$
CREATE PROCEDURE sp_branch_deliver(
    IN p_fax_id INT,
    IN p_soldier_id INT,
    IN p_received_at DATETIME,
    IN p_machine_name VARCHAR(128)
)
SQL SECURITY DEFINER
BEGIN
    DECLARE v_username VARCHAR(128);
    DECLARE v_branch_id INT DEFAULT 0;
    DECLARE v_registry_no VARCHAR(32) DEFAULT NULL;
    DECLARE v_recipient_id BIGINT DEFAULT 0;
    DECLARE v_old_receiver VARCHAR(150) DEFAULT NULL;
    DECLARE v_old_received_at DATETIME DEFAULT NULL;
    DECLARE v_soldier_name VARCHAR(150) DEFAULT NULL;
    DECLARE v_soldier_branch INT DEFAULT 0;
    DECLARE v_soldier_discharged TINYINT(1) DEFAULT 1;
    DECLARE v_effective_time DATETIME;

    DECLARE EXIT HANDLER FOR SQLEXCEPTION
    BEGIN
        ROLLBACK;
        RESIGNAL;
    END;

    SET v_username = SUBSTRING_INDEX(USER(), '@', 1);
    SELECT COALESCE((
        SELECT id FROM branches
        WHERE db_username = v_username AND is_active = 1
        LIMIT 1
    ), 0) INTO v_branch_id;

    IF v_branch_id = 0 THEN
        SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'الحساب معطل أو غير مصرح له';
    END IF;

    START TRANSACTION;

    SELECT (
        SELECT registry_no FROM faxes
        WHERE id = p_fax_id AND deleted_at IS NULL
        FOR UPDATE
    ) INTO v_registry_no;

    IF v_registry_no IS NULL THEN
        SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'الفاكس غير موجود أو محذوف';
    END IF;

    SELECT COALESCE((
        SELECT id FROM fax_recipients
        WHERE fax_id = p_fax_id AND branch_id = v_branch_id
        FOR UPDATE
    ), 0) INTO v_recipient_id;

    IF v_recipient_id = 0 THEN
        SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'هذا الفاكس غير موجه إلى فرعك';
    END IF;

    SELECT receiver_name, received_at
    INTO v_old_receiver, v_old_received_at
    FROM fax_recipients
    WHERE id = v_recipient_id;

    SELECT COALESCE((
        SELECT branch_id FROM soldiers WHERE id = p_soldier_id FOR UPDATE
    ), 0) INTO v_soldier_branch;

    IF v_soldier_branch = 0 OR v_soldier_branch <> v_branch_id THEN
        SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'المجند لا ينتمي إلى فرعك';
    END IF;

    SELECT name, is_discharged
    INTO v_soldier_name, v_soldier_discharged
    FROM soldiers
    WHERE id = p_soldier_id;

    IF v_soldier_discharged = 1 THEN
        SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'تم تسريح هذا المجند ولا يمكن تسجيل الاستلام باسمه';
    END IF;

    SET v_effective_time = COALESCE(p_received_at, NOW());

    UPDATE fax_recipients
    SET received_at = v_effective_time,
        receiver_soldier_id = p_soldier_id,
        receiver_name = v_soldier_name
    WHERE id = v_recipient_id;

    INSERT INTO audit_log (at, actor, machine_name, action, entity, entity_id, details)
    VALUES (
        NOW(),
        v_username,
        COALESCE(NULLIF(TRIM(p_machine_name), ''), 'unknown'),
        'Delivery',
        'fax',
        p_fax_id,
        JSON_OBJECT(
            'registry_no', v_registry_no,
            'branch_id', v_branch_id,
            'receiver_name', JSON_OBJECT('old', v_old_receiver, 'new', v_soldier_name),
            'received_at', JSON_OBJECT(
                'old', IF(v_old_received_at IS NULL, NULL, DATE_FORMAT(v_old_received_at, '%Y-%m-%d %H:%i:%s')),
                'new', DATE_FORMAT(v_effective_time, '%Y-%m-%d %H:%i:%s')
            )
        )
    );

    COMMIT;
END$$

DROP PROCEDURE IF EXISTS sp_branch_new_since$$
CREATE PROCEDURE sp_branch_new_since(IN p_last_recipient_id BIGINT)
SQL SECURITY DEFINER
BEGIN
    DECLARE v_username VARCHAR(128);
    DECLARE v_branch_id INT DEFAULT 0;

    SET v_username = SUBSTRING_INDEX(USER(), '@', 1);
    SELECT COALESCE((
        SELECT id FROM branches
        WHERE db_username = v_username AND is_active = 1
        LIMIT 1
    ), 0) INTO v_branch_id;

    IF v_branch_id = 0 THEN
        SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'الحساب معطل أو غير مصرح له';
    END IF;

    SELECT
        fr.id AS RecipientId,
        f.id AS FaxId,
        f.registry_no AS RegistryNo,
        f.subject AS Subject,
        fr.assigned_at AS AssignedAt
    FROM fax_recipients fr
    INNER JOIN faxes f ON f.id = fr.fax_id
    WHERE fr.branch_id = v_branch_id
      AND fr.id > COALESCE(p_last_recipient_id, 0)
      AND f.deleted_at IS NULL
    ORDER BY fr.id ASC;
END$$

DROP PROCEDURE IF EXISTS sp_branch_log$$
CREATE PROCEDURE sp_branch_log(IN p_action VARCHAR(32), IN p_fax_id INT, IN p_machine_name VARCHAR(128))
SQL SECURITY DEFINER
BEGIN
    DECLARE v_username VARCHAR(128);
    DECLARE v_branch_id INT DEFAULT 0;
    DECLARE v_registry_no VARCHAR(32) DEFAULT NULL;

    SET v_username = SUBSTRING_INDEX(USER(), '@', 1);
    SELECT COALESCE((
        SELECT id FROM branches
        WHERE db_username = v_username AND is_active = 1
        LIMIT 1
    ), 0) INTO v_branch_id;

    IF v_branch_id = 0 THEN
        SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'الحساب معطل أو غير مصرح له';
    END IF;

    IF p_action NOT IN ('Download', 'Print', 'Export') THEN
        SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'إجراء التدقيق غير مسموح به للفرع';
    END IF;

    SELECT (
        SELECT registry_no FROM faxes
        WHERE id = p_fax_id AND deleted_at IS NULL
        LIMIT 1
    ) INTO v_registry_no;

    IF v_registry_no IS NULL THEN
        SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'الفاكس غير موجود أو محذوف';
    END IF;

    INSERT INTO audit_log (at, actor, machine_name, action, entity, entity_id, details)
    VALUES (
        NOW(),
        v_username,
        COALESCE(NULLIF(TRIM(p_machine_name), ''), 'unknown'),
        p_action,
        'fax',
        p_fax_id,
        JSON_OBJECT('registry_no', v_registry_no, 'branch_id', v_branch_id)
    );
END$$

DROP PROCEDURE IF EXISTS sp_branch_list_branches$$
CREATE PROCEDURE sp_branch_list_branches()
SQL SECURITY DEFINER
BEGIN
    DECLARE v_username VARCHAR(128);
    DECLARE v_branch_id INT DEFAULT 0;

    SET v_username = SUBSTRING_INDEX(USER(), '@', 1);
    SELECT COALESCE((
        SELECT id FROM branches
        WHERE db_username = v_username AND is_active = 1
        LIMIT 1
    ), 0) INTO v_branch_id;

    IF v_branch_id = 0 THEN
        SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'الحساب معطل أو غير مصرح له';
    END IF;

    SELECT
        id AS Id,
        name AS Name,
        '' AS DbUsername,
        is_active AS IsActive
    FROM branches
    WHERE is_active = 1
    ORDER BY name;
END$$

DROP PROCEDURE IF EXISTS sp_branch_list_sources$$
CREATE PROCEDURE sp_branch_list_sources()
SQL SECURITY DEFINER
BEGIN
    DECLARE v_username VARCHAR(128);
    DECLARE v_branch_id INT DEFAULT 0;

    SET v_username = SUBSTRING_INDEX(USER(), '@', 1);
    SELECT COALESCE((
        SELECT id FROM branches
        WHERE db_username = v_username AND is_active = 1
        LIMIT 1
    ), 0) INTO v_branch_id;

    IF v_branch_id = 0 THEN
        SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'الحساب معطل أو غير مصرح له';
    END IF;

    SELECT
        id AS Id,
        name AS Name
    FROM sources
    ORDER BY name;
END$$

DROP PROCEDURE IF EXISTS sp_branch_get_setting$$
CREATE PROCEDURE sp_branch_get_setting(IN p_key VARCHAR(64))
SQL SECURITY DEFINER
BEGIN
    DECLARE v_username VARCHAR(128);
    DECLARE v_branch_id INT DEFAULT 0;

    SET v_username = SUBSTRING_INDEX(USER(), '@', 1);
    SELECT COALESCE((
        SELECT id FROM branches
        WHERE db_username = v_username AND is_active = 1
        LIMIT 1
    ), 0) INTO v_branch_id;

    IF v_branch_id = 0 THEN
        SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'الحساب معطل أو غير مصرح له';
    END IF;

    IF p_key NOT IN ('logo', 'reminder_minutes') THEN
        SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'الإعداد المطلوب غير متاح للفرع';
    END IF;

    SELECT `value`
    FROM settings
    WHERE `key` = p_key
    LIMIT 1;
END$$

DROP PROCEDURE IF EXISTS sp_branch_get_template$$
CREATE PROCEDURE sp_branch_get_template(IN p_type VARCHAR(32))
SQL SECURITY DEFINER
BEGIN
    DECLARE v_username VARCHAR(128);
    DECLARE v_branch_id INT DEFAULT 0;

    SET v_username = SUBSTRING_INDEX(USER(), '@', 1);
    SELECT COALESCE((
        SELECT id FROM branches
        WHERE db_username = v_username AND is_active = 1
        LIMIT 1
    ), 0) INTO v_branch_id;

    IF v_branch_id = 0 THEN
        SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'الحساب معطل أو غير مصرح له';
    END IF;

    IF p_type NOT IN ('fax', 'presentation') THEN
        SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'القالب المطلوب غير متاح للفرع';
    END IF;

    SELECT `file`
    FROM templates
    WHERE `type` = p_type
    LIMIT 1;
END$$

DELIMITER ;

GRANT EXECUTE ON PROCEDURE sp_branch_login TO fax_branch;
GRANT EXECUTE ON PROCEDURE sp_branch_server_now TO fax_branch;
GRANT EXECUTE ON PROCEDURE sp_branch_list_soldiers TO fax_branch;
GRANT EXECUTE ON PROCEDURE sp_branch_list_faxes TO fax_branch;
GRANT EXECUTE ON PROCEDURE sp_branch_get_fax TO fax_branch;
GRANT EXECUTE ON PROCEDURE sp_branch_read_chunk TO fax_branch;
GRANT EXECUTE ON PROCEDURE sp_branch_deliver TO fax_branch;
GRANT EXECUTE ON PROCEDURE sp_branch_new_since TO fax_branch;
GRANT EXECUTE ON PROCEDURE sp_branch_log TO fax_branch;
GRANT EXECUTE ON PROCEDURE sp_branch_list_branches TO fax_branch;
GRANT EXECUTE ON PROCEDURE sp_branch_list_sources TO fax_branch;
GRANT EXECUTE ON PROCEDURE sp_branch_get_setting TO fax_branch;
GRANT EXECUTE ON PROCEDURE sp_branch_get_template TO fax_branch;
