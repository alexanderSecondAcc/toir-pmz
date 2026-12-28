-- Бизнес-логика на стороне БД. Ошибки правил: SQLSTATE P0001, API отдаёт их как 409.

-- Допустимые переходы статуса заявки
CREATE FUNCTION core.trg_request_check() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF NEW.status <> OLD.status THEN
        IF (OLD.status, NEW.status) NOT IN (
            ('new', 'assigned'), ('new', 'cancelled'),
            ('assigned', 'in_progress'), ('assigned', 'cancelled'),
            ('in_progress', 'waiting'), ('in_progress', 'done'),
            ('waiting', 'in_progress'), ('waiting', 'cancelled'),
            ('done', 'closed'), ('done', 'in_progress')) THEN
            RAISE EXCEPTION 'Недопустимый переход статуса заявки: % → %', OLD.status, NEW.status;
        END IF;
        IF NEW.status = 'assigned' AND NEW.brigade_id IS NULL THEN
            RAISE EXCEPTION 'Не назначена бригада';
        END IF;
        IF NEW.status = 'done' AND coalesce(trim(NEW.report), '') = '' THEN
            RAISE EXCEPTION 'Не заполнен отчёт о выполненных работах';
        END IF;

        IF NEW.status = 'in_progress' THEN
            NEW.started_at := coalesce(NEW.started_at, now());
            NEW.completed_at := NULL;
        ELSIF NEW.status = 'done' THEN
            NEW.completed_at := coalesce(NEW.completed_at, now());
        ELSIF NEW.status IN ('closed', 'cancelled') THEN
            NEW.closed_at := now();
        END IF;
    END IF;
    RETURN NEW;
END $$;

CREATE TRIGGER request_check BEFORE UPDATE ON core.requests
    FOR EACH ROW EXECUTE FUNCTION core.trg_request_check();

-- История, учёт простоя и статус оборудования
CREATE FUNCTION core.trg_request_effects() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
    v_old    text := CASE WHEN TG_OP = 'UPDATE' THEN OLD.status END;
    v_reason text := CASE NEW.type WHEN 'emergency' THEN 'emergency' ELSE 'planned' END;
    v_other  core.requests;
BEGIN
    IF v_old IS NOT DISTINCT FROM NEW.status THEN RETURN NULL; END IF;

    INSERT INTO core.request_history (request_id, old_status, new_status, changed_by)
    VALUES (NEW.id, v_old, NEW.status, NEW.changed_by);

    -- простой начинается: авария - сразу, плановое ТО - с началом работ
    IF (TG_OP = 'INSERT' AND NEW.type = 'emergency') OR NEW.status IN ('in_progress', 'waiting') THEN
        IF NEW.status = 'waiting' THEN v_reason := 'no_materials'; END IF;
        UPDATE core.downtimes SET ended_at = now()
         WHERE equipment_id = NEW.equipment_id AND ended_at IS NULL
           AND (request_id IS NULL OR (request_id = NEW.id AND reason <> v_reason));
        INSERT INTO core.downtimes (equipment_id, request_id, reason)
        VALUES (NEW.equipment_id, NEW.id, v_reason)
        ON CONFLICT (equipment_id) WHERE ended_at IS NULL DO NOTHING;
        UPDATE core.equipment SET status = 'repair'
         WHERE id = NEW.equipment_id AND status <> 'repair';
    END IF;

    -- простой заканчивается; если оборудование держит другая заявка, он переходит на неё
    IF NEW.status IN ('done', 'closed', 'cancelled') THEN
        SELECT * INTO v_other FROM core.requests r
         WHERE r.equipment_id = NEW.equipment_id AND r.id <> NEW.id
           AND (r.status IN ('in_progress', 'waiting')
                OR (r.type = 'emergency' AND r.status IN ('new', 'assigned')))
         ORDER BY r.id LIMIT 1;

        UPDATE core.downtimes
           SET ended_at = greatest(started_at, least(coalesce(NEW.completed_at, now()), now()))
         WHERE request_id = NEW.id AND ended_at IS NULL;

        IF v_other.id IS NOT NULL THEN
            INSERT INTO core.downtimes (equipment_id, request_id, reason)
            VALUES (NEW.equipment_id, v_other.id,
                    CASE WHEN v_other.status = 'waiting' THEN 'no_materials'
                         WHEN v_other.type = 'emergency' THEN 'emergency' ELSE 'planned' END)
            ON CONFLICT (equipment_id) WHERE ended_at IS NULL DO NOTHING;
        ELSIF NEW.status IN ('closed', 'cancelled') THEN
            UPDATE core.equipment SET status = 'active'
             WHERE id = NEW.equipment_id AND status = 'repair';
        END IF;
    END IF;

    -- отменённая заявка возвращает строку графика в план
    IF NEW.status = 'cancelled' AND NEW.schedule_id IS NOT NULL THEN
        UPDATE core.schedule SET status = 'planned' WHERE id = NEW.schedule_id;
    END IF;
    RETURN NULL;
END $$;

CREATE TRIGGER request_effects AFTER INSERT OR UPDATE ON core.requests
    FOR EACH ROW EXECUTE FUNCTION core.trg_request_effects();

-- Ручной перевод оборудования в простой и обратно
CREATE FUNCTION core.trg_equipment_idle() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF NEW.status = 'idle' THEN
        INSERT INTO core.downtimes (equipment_id, reason) VALUES (NEW.id, 'other')
        ON CONFLICT (equipment_id) WHERE ended_at IS NULL DO NOTHING;
    ELSE
        UPDATE core.downtimes SET ended_at = now()
         WHERE equipment_id = NEW.id AND request_id IS NULL AND ended_at IS NULL;
    END IF;
    RETURN NULL;
END $$;

CREATE TRIGGER equipment_idle AFTER UPDATE OF status ON core.equipment
    FOR EACH ROW WHEN (OLD.status IS DISTINCT FROM NEW.status)
    EXECUTE FUNCTION core.trg_equipment_idle();

-- Списание материала: только по заявке в работе и не больше остатка
CREATE FUNCTION core.write_off_material(
    p_request_id int, p_material_id int, p_quantity numeric, p_comment text, p_user text, p_client_id uuid DEFAULT NULL)
RETURNS TABLE (writeoff_id int, stock_left numeric, is_low boolean) LANGUAGE plpgsql AS $$
DECLARE
    v_status text;
    v_mat    core.materials;
BEGIN
    -- повторная отправка того же списания возвращает прежний результат
    SELECT x.id, m.stock, m.stock <= m.min_stock INTO writeoff_id, stock_left, is_low
      FROM core.material_writeoffs x JOIN core.materials m ON m.id = x.material_id
     WHERE x.client_id = p_client_id AND x.request_id = p_request_id;
    IF FOUND THEN RETURN NEXT; RETURN; END IF;

    SELECT status INTO v_status FROM core.requests WHERE id = p_request_id FOR SHARE;
    IF v_status IS NULL THEN
        RAISE EXCEPTION 'Заявка не найдена';
    ELSIF v_status NOT IN ('in_progress', 'waiting') THEN
        RAISE EXCEPTION 'Материалы списываются только по заявке, которая находится в работе';
    END IF;

    SELECT * INTO v_mat FROM core.materials WHERE id = p_material_id FOR UPDATE;
    IF v_mat.id IS NULL THEN
        RAISE EXCEPTION 'Материал не найден';
    ELSIF v_mat.stock < p_quantity THEN
        RAISE EXCEPTION 'Недостаточно материала «%»: остаток % %', v_mat.name, v_mat.stock, v_mat.unit;
    END IF;

    INSERT INTO core.material_writeoffs (client_id, request_id, material_id, quantity, comment, created_by)
    VALUES (p_client_id, p_request_id, p_material_id, p_quantity, p_comment, p_user) RETURNING id INTO writeoff_id;
    UPDATE core.materials SET stock = stock - p_quantity WHERE id = p_material_id RETURNING stock INTO stock_left;
    is_low := stock_left <= v_mat.min_stock;
    RETURN NEXT;
END $$;

-- Закрытие заявки. Для планового ТО назначает следующее: TO-1 → TO-2 → TO-3 → TO-4 → TO-1
CREATE FUNCTION core.close_request(p_request_id int, p_user text)
RETURNS date LANGUAGE plpgsql AS $$
DECLARE
    v_schedule_id int;
    v_plan        core.schedule;
    v_next_code   text;
    v_next_date   date;
BEGIN
    UPDATE core.requests SET status = 'closed', changed_by = p_user
     WHERE id = p_request_id RETURNING schedule_id INTO v_schedule_id;
    IF v_schedule_id IS NULL THEN RETURN NULL; END IF;

    UPDATE core.schedule SET status = 'done' WHERE id = v_schedule_id RETURNING * INTO v_plan;
    v_next_code := CASE v_plan.type_code
        WHEN 'TO-1' THEN 'TO-2' WHEN 'TO-2' THEN 'TO-3'
        WHEN 'TO-3' THEN 'TO-4' WHEN 'TO-4' THEN 'TO-1' END;
    IF v_next_code IS NULL THEN RETURN NULL; END IF;

    -- период в месяцах: 30 → 1, 90 → 3, 180 → 6, 365 → 12
    SELECT v_plan.planned_date + make_interval(months => period_days / 30)
      INTO v_next_date FROM core.maintenance_types WHERE code = v_next_code;
    INSERT INTO core.schedule (equipment_id, type_code, planned_date, brigade_id)
    VALUES (v_plan.equipment_id, v_next_code, v_next_date, v_plan.brigade_id)
    ON CONFLICT DO NOTHING;
    RETURN v_next_date;
END $$;

-- Простои за период: учитываются только часы внутри периода
CREATE FUNCTION core.report_downtime(p_from date, p_to date, p_workshop_id int DEFAULT NULL)
RETURNS TABLE (workshop text, inventory_number text, equipment text, reason text, hours numeric)
LANGUAGE sql STABLE AS $$
    SELECT w.name, e.inventory_number, e.name || ' ' || e.model, d.reason,
           round(sum(extract(epoch FROM
               least(coalesce(d.ended_at, now()), (p_to + 1)::timestamptz)
               - greatest(d.started_at, p_from::timestamptz)) / 3600), 1)
      FROM core.downtimes d
      JOIN core.equipment e ON e.id = d.equipment_id
      JOIN core.workshops w ON w.id = e.workshop_id
     WHERE d.started_at < (p_to + 1)::timestamptz
       AND coalesce(d.ended_at, now()) > p_from::timestamptz
       AND (p_workshop_id IS NULL OR w.id = p_workshop_id)
     GROUP BY w.name, e.inventory_number, e.name, e.model, d.reason
$$;
