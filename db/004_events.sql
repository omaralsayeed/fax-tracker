-- Fax Tracking System — Scheduled Events
-- Requires MariaDB event_scheduler=ON.

DELIMITER $$

DROP EVENT IF EXISTS ev_discharge$$

CREATE EVENT ev_discharge
ON SCHEDULE EVERY 1 DAY
STARTS (TIMESTAMP(CURDATE() + INTERVAL 1 DAY, '00:05:00'))
DO
BEGIN
    DECLARE EXIT HANDLER FOR SQLEXCEPTION
    BEGIN
        ROLLBACK;
        RESIGNAL;
    END;

    START TRANSACTION;

    INSERT INTO audit_log (at, actor, machine_name, action, entity, entity_id, details)
    SELECT
        NOW(),
        'system',
        'server',
        'Discharge',
        'soldier',
        s.id,
        JSON_OBJECT(
            'name', s.name,
            'branch_id', s.branch_id,
            'discharge_date', DATE_FORMAT(s.discharge_date, '%Y-%m-%d'),
            'is_discharged', JSON_OBJECT('old', FALSE, 'new', TRUE),
            'mobile_erased', TRUE
        )
    FROM soldiers s
    WHERE s.is_discharged = 0
      AND s.discharge_date <= CURDATE()
    FOR UPDATE;

    UPDATE soldiers
    SET is_discharged = 1,
        mobile = NULL
    WHERE is_discharged = 0
      AND discharge_date <= CURDATE();

    COMMIT;
END$$

DELIMITER ;
