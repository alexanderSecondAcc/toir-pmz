-- Импорт подготовленных CSV (db/data) через временные таблицы
SET datestyle TO 'ISO, DMY';
SET client_encoding TO 'UTF8';

COPY core.workshops (number, name, short_name, purpose, chief, master)
FROM '/data/workshops.csv' (FORMAT csv, HEADER, DELIMITER ';');

CREATE TEMP TABLE t_brigades (number int, specialization text, headcount int, workshop int);
COPY t_brigades FROM '/data/brigades.csv' (FORMAT csv, HEADER, DELIMITER ';');
INSERT INTO core.brigades (number, specialization, headcount, workshop_id)
SELECT t.number, specialization, headcount, w.id
FROM t_brigades t JOIN core.workshops w ON w.number = t.workshop ORDER BY t.number;

COPY core.maintenance_types (code, name, period_days, description)
FROM '/data/maintenance_types.csv' (FORMAT csv, HEADER, DELIMITER ';');

-- «8-24» разбирается на минимум и максимум
CREATE TEMP TABLE t_norms (model text, to1 text, to2 text, to3 text, to4 text, tp text, kr text);
COPY t_norms FROM '/data/norms.csv' (FORMAT csv, HEADER, DELIMITER ';');
INSERT INTO core.maintenance_norms (model, type_code, hours_min, hours_max)
SELECT model, v.code, split_part(v.h, '-', 1)::numeric,
       coalesce(nullif(split_part(v.h, '-', 2), ''), v.h)::numeric
FROM t_norms, LATERAL (VALUES ('TO-1', to1), ('TO-2', to2), ('TO-3', to3),
                              ('TO-4', to4), ('TP', tp), ('KR', kr)) v(code, h);

CREATE TEMP TABLE t_equipment (inv text, name text, model text, commissioned date, status text, workshop int, critical text);
COPY t_equipment FROM '/data/equipment.csv' (FORMAT csv, HEADER, DELIMITER ';');
INSERT INTO core.equipment (inventory_number, name, model, commissioned_on, workshop_id, is_critical)
SELECT inv, t.name, model, commissioned, w.id, critical = 'да'
FROM t_equipment t JOIN core.workshops w ON w.number = t.workshop ORDER BY inv;

COPY core.materials (code, name, unit, stock, min_stock, location)
FROM '/data/materials.csv' (FORMAT csv, HEADER, DELIMITER ';');

CREATE TEMP TABLE t_schedule (inv text, code text, planned date, brigade int);
COPY t_schedule FROM '/data/schedule_2027.csv' (FORMAT csv, HEADER, DELIMITER ';');
INSERT INTO core.schedule (equipment_id, type_code, planned_date, brigade_id)
SELECT e.id, t.code, t.planned, b.id
FROM t_schedule t
JOIN core.equipment e ON e.inventory_number = t.inv
JOIN core.brigades b ON b.number = t.brigade ORDER BY t.planned;

-- Учебные учётные записи, пароль у всех один: Toir2027!
CREATE TEMP TABLE t_users (email text, full_name text, role text, workshop int, brigade int);
COPY t_users FROM '/data/users.csv' (FORMAT csv, HEADER, DELIMITER ';');
INSERT INTO auth.users (email, password_hash, full_name, role, workshop_id, brigade_id)
SELECT email, crypt('Toir2027!', gen_salt('bf', 11)), full_name, role, w.id, b.id
FROM t_users t
LEFT JOIN core.workshops w ON w.number = t.workshop
LEFT JOIN core.brigades b ON b.number = t.brigade;

-- Статусы «В ремонте» и «В простое» из исходной таблицы оформляются заявкой и простоем
INSERT INTO core.requests (equipment_id, type, type_code, priority, description, brigade_id, status, created_by, changed_by)
SELECT e.id, 'emergency', 'TP', 'medium', 'Оборудование находилось в ремонте на момент ввода системы',
       b.id, 'assigned', 'Импорт', 'Импорт'
FROM t_equipment t
JOIN core.equipment e ON e.inventory_number = t.inv
JOIN core.brigades b ON b.workshop_id = e.workshop_id
WHERE t.status = 'В ремонте' ORDER BY t.inv;

UPDATE core.equipment e SET status = 'idle'
FROM t_equipment t WHERE t.inv = e.inventory_number AND t.status = 'В простое';
