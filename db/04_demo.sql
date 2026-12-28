-- Демонстрационная история за последние месяцы, чтобы дашборд и отчёты были не пустыми.
-- Данные вымышленные. Для чистой базы файл можно удалить.
DO $$
DECLARE
    d    record;
    v_id int;
    v_t  timestamptz;
BEGIN
    FOR d IN SELECT * FROM (VALUES
        ('EQ-001', 'emergency', 'TP',   75, 14, 'М-005', 2, 'Повышенный шум шпинделя',           'Износ подшипников',      'Подшипники заменены'),
        ('EQ-006', 'emergency', 'TP',   68,  9, 'М-006', 5, 'Нестабильная сварочная дуга',       'Перегрузка аппарата',    'Заменён токоподвод, выполнена пробная сварка'),
        ('EQ-002', 'planned',   'TO-1', 60,  4, 'М-002', 2, 'Плановое ТО',                       NULL,                     'Осмотр, смазка, проверка креплений'),
        ('EQ-008', 'emergency', 'TP',   52, 11, 'М-008', 1, 'Печь не держит температуру',        'Отказ термопары',        'Термопара заменена'),
        ('EQ-011', 'planned',   'TO-2', 45,  6, 'М-009', 20,'Плановое ТО',                       NULL,                     'Проверка изоляции, долив масла'),
        ('EQ-006', 'emergency', 'TP',   33, 16, 'М-007', 10,'Отключение по перегреву',           'Повреждение кабеля',     'Кабель заменён'),
        ('EQ-013', 'emergency', 'TP',   24,  7, 'М-005', 2, 'Вибрация электродвигателя',         'Износ подшипника',       'Подшипники заменены, выполнена центровка'),
        ('EQ-001', 'planned',   'TO-1', 15,  4, 'М-001', 12,'Плановое ТО',                       NULL,                     'Заменены масло и фильтр, вибрация в норме'),
        ('EQ-003', 'emergency', 'TP',    8, 20, 'М-005', 4, 'Люфт расточного шпинделя',          'Износ опор',             'Опоры заменены, станок проверен')
    ) x(inv, type, code, days, hours, mat, qty, descr, cause, report)
    LOOP
        v_t := date_trunc('day', now()) - make_interval(days => d.days) + interval '9 hours';
        INSERT INTO core.requests (equipment_id, type, type_code, priority, description, cause, brigade_id,
                                   status, created_by, changed_by, created_at)
        SELECT e.id, d.type, d.code, CASE d.type WHEN 'emergency' THEN 'high' ELSE 'medium' END, d.descr, d.cause,
               b.id, 'assigned', 'Демо', 'Демо', v_t
        FROM core.equipment e JOIN core.brigades b ON b.workshop_id = e.workshop_id
        WHERE e.inventory_number = d.inv RETURNING id INTO v_id;

        UPDATE core.requests SET status = 'in_progress', started_at = v_t + interval '1 hour' WHERE id = v_id;
        -- остаток в materials.csv дан уже после этих списаний
        UPDATE core.materials SET stock = stock + d.qty WHERE code = d.mat;
        PERFORM core.write_off_material(v_id, (SELECT id FROM core.materials WHERE code = d.mat), d.qty, 'Демо', 'Демо');
        UPDATE core.requests SET status = 'done', report = d.report WHERE id = v_id;
        PERFORM core.close_request(v_id, 'Демо');

        -- сдвигаем даты в прошлое
        UPDATE core.requests SET completed_at = v_t + make_interval(hours => d.hours),
                                 closed_at = v_t + make_interval(hours => d.hours + 1) WHERE id = v_id;
        UPDATE core.downtimes SET started_at = v_t, ended_at = v_t + make_interval(hours => d.hours) WHERE request_id = v_id;
        UPDATE core.material_writeoffs SET created_at = v_t + interval '2 hours' WHERE request_id = v_id;
        UPDATE core.request_history SET changed_at = v_t WHERE request_id = v_id;
    END LOOP;
END $$;
