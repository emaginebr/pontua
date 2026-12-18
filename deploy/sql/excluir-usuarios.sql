-- Exclui usuários (por email) e todas as empresas das quais são donos, com todos os dados delas.
-- Banco: PostgreSQL do Pontua (schema da feature 007).
--
-- Como usar:
--   psql "<connection string>" -v ON_ERROR_STOP=1 -v emails='a@exemplo.com,b@exemplo.com' -f excluir-usuarios.sql
-- `emails` é obrigatório: lista separada por vírgula (sem diferenciar maiúsculas). Sem ela, o psql
-- não substitui a variável, a consulta falha e nada é apagado.
-- Tudo roda numa transação: qualquer erro desfaz tudo. Para só simular, troque o COMMIT do
-- final por ROLLBACK e leia as contagens impressas.
--
-- Precisa de um usuário dono da tabela `punches` (o script desliga e religa o trigger
-- `punches_immutable`, que bloqueia DELETE em marcações).
--
-- ATENÇÃO: assinaturas no Asaas NÃO são canceladas por este script. A lista impressa no
-- início mostra as assinaturas/clientes Asaas das empresas excluídas: cancele-as no painel.
--
-- O script ABORTA (sem apagar nada) se algum desses usuários tiver deixado registros
-- obrigatórios em empresas de OUTROS donos (marcações, jornadas, equipes, convites etc.):
-- nesse caso é preciso decidir à parte o que fazer com esses dados.

\set ON_ERROR_STOP on
BEGIN;

CREATE TEMP TABLE tu ON COMMIT DROP AS
SELECT user_id, email FROM users
WHERE lower(email) = ANY (string_to_array(lower(replace(:'emails', ' ', '')), ','));

CREATE TEMP TABLE tc ON COMMIT DROP AS
SELECT company_id, name FROM companies WHERE owner_user_id IN (SELECT user_id FROM tu);

\echo '== Usuários a excluir'
SELECT user_id, email FROM tu ORDER BY user_id;
\echo '== Empresas a excluir (donas)'
SELECT company_id, name FROM tc ORDER BY company_id;
\echo '== Asaas: cancelar manualmente no painel'
SELECT s.company_id, s.plan, s.provider_subscription_id, b.asaas_customer_id
FROM tc
LEFT JOIN company_subscriptions s ON s.company_id = tc.company_id
LEFT JOIN company_billing_profiles b ON b.company_id = tc.company_id
WHERE s.provider_subscription_id IS NOT NULL OR b.asaas_customer_id IS NOT NULL;

-- Trava: registros obrigatórios dos usuários em empresas de outros donos.
DO $$
DECLARE n int;
BEGIN
  SELECT
      (SELECT count(*) FROM punches p WHERE p.company_id NOT IN (SELECT company_id FROM tc)
         AND (p.created_by_user_id IN (SELECT user_id FROM tu)
              OR p.member_id IN (SELECT member_id FROM members WHERE user_id IN (SELECT user_id FROM tu))))
    + (SELECT count(*) FROM punch_status_changes x JOIN punches p ON p.punch_id = x.punch_id
         WHERE p.company_id NOT IN (SELECT company_id FROM tc) AND x.changed_by_user_id IN (SELECT user_id FROM tu))
    + (SELECT count(*) FROM schedules WHERE company_id NOT IN (SELECT company_id FROM tc) AND created_by_user_id IN (SELECT user_id FROM tu))
    + (SELECT count(*) FROM teams WHERE company_id NOT IN (SELECT company_id FROM tc) AND created_by_user_id IN (SELECT user_id FROM tu))
    + (SELECT count(*) FROM invitations WHERE company_id NOT IN (SELECT company_id FROM tc) AND created_by_user_id IN (SELECT user_id FROM tu))
    + (SELECT count(*) FROM team_members tm JOIN teams t ON t.team_id = tm.team_id
         WHERE t.company_id NOT IN (SELECT company_id FROM tc) AND tm.added_by_user_id IN (SELECT user_id FROM tu))
    + (SELECT count(*) FROM team_managers tm JOIN teams t ON t.team_id = tm.team_id
         WHERE t.company_id NOT IN (SELECT company_id FROM tc) AND tm.assigned_by_user_id IN (SELECT user_id FROM tu))
    + (SELECT count(*) FROM member_positions mp JOIN members m ON m.member_id = mp.member_id
         WHERE m.company_id NOT IN (SELECT company_id FROM tc) AND mp.created_by_user_id IN (SELECT user_id FROM tu)
           AND m.user_id NOT IN (SELECT user_id FROM tu))
  INTO n;
  IF n > 0 THEN
    RAISE EXCEPTION 'Abortado: % registro(s) obrigatório(s) desses usuários em empresas de outros donos.', n;
  END IF;
END $$;

-- ===== Empresas (tc) e tudo o que pertence a elas =====
UPDATE users SET onboarding_company_id = NULL WHERE onboarding_company_id IN (SELECT company_id FROM tc);

DELETE FROM company_subscriptions WHERE company_id IN (SELECT company_id FROM tc);
DELETE FROM plan_changes          WHERE company_id IN (SELECT company_id FROM tc);
DELETE FROM payment_webhook_events
 WHERE provider_payment_id IN (SELECT provider_payment_id FROM payments WHERE company_id IN (SELECT company_id FROM tc));
DELETE FROM payments                 WHERE company_id IN (SELECT company_id FROM tc);
DELETE FROM company_billing_profiles WHERE company_id IN (SELECT company_id FROM tc);
DELETE FROM email_messages           WHERE company_id IN (SELECT company_id FROM tc);
DELETE FROM invitations              WHERE company_id IN (SELECT company_id FROM tc);

ALTER TABLE punches DISABLE TRIGGER punches_immutable;
DELETE FROM punch_status_changes
 WHERE punch_id IN (SELECT punch_id FROM punches WHERE company_id IN (SELECT company_id FROM tc));
DELETE FROM punches WHERE company_id IN (SELECT company_id FROM tc);
ALTER TABLE punches ENABLE TRIGGER punches_immutable;

DELETE FROM team_managers  WHERE team_id IN (SELECT team_id FROM teams WHERE company_id IN (SELECT company_id FROM tc));
DELETE FROM team_members   WHERE team_id IN (SELECT team_id FROM teams WHERE company_id IN (SELECT company_id FROM tc));
DELETE FROM member_positions WHERE member_id IN (SELECT member_id FROM members WHERE company_id IN (SELECT company_id FROM tc));
DELETE FROM schedule_periods WHERE schedule_id IN (SELECT schedule_id FROM schedules WHERE company_id IN (SELECT company_id FROM tc));
DELETE FROM schedule_days    WHERE schedule_id IN (SELECT schedule_id FROM schedules WHERE company_id IN (SELECT company_id FROM tc));
DELETE FROM schedules WHERE company_id IN (SELECT company_id FROM tc);
DELETE FROM teams     WHERE company_id IN (SELECT company_id FROM tc);
DELETE FROM positions WHERE company_id IN (SELECT company_id FROM tc);
DELETE FROM members   WHERE company_id IN (SELECT company_id FROM tc);
DELETE FROM companies WHERE company_id IN (SELECT company_id FROM tc);

-- ===== Vínculos dos usuários em empresas de outros donos (sem marcações, garantido pela trava) =====
CREATE TEMP TABLE tm ON COMMIT DROP AS
SELECT member_id FROM members WHERE user_id IN (SELECT user_id FROM tu);

DELETE FROM team_managers    WHERE member_id IN (SELECT member_id FROM tm);
DELETE FROM team_members     WHERE member_id IN (SELECT member_id FROM tm);
DELETE FROM member_positions WHERE member_id IN (SELECT member_id FROM tm);
DELETE FROM schedule_periods WHERE schedule_id IN (SELECT schedule_id FROM schedules WHERE member_id IN (SELECT member_id FROM tm));
DELETE FROM schedule_days    WHERE schedule_id IN (SELECT schedule_id FROM schedules WHERE member_id IN (SELECT member_id FROM tm));
DELETE FROM schedules        WHERE member_id IN (SELECT member_id FROM tm);
DELETE FROM members          WHERE member_id IN (SELECT member_id FROM tm);

-- ===== Referências opcionais aos usuários em dados de outras empresas =====
UPDATE company_billing_profiles SET updated_by_user_id   = NULL WHERE updated_by_user_id   IN (SELECT user_id FROM tu);
UPDATE company_subscriptions    SET scheduled_by_user_id = NULL WHERE scheduled_by_user_id IN (SELECT user_id FROM tu);
UPDATE payments                 SET created_by_user_id   = NULL WHERE created_by_user_id   IN (SELECT user_id FROM tu);
UPDATE plan_changes             SET changed_by_user_id   = NULL WHERE changed_by_user_id   IN (SELECT user_id FROM tu);
UPDATE positions                SET archived_by_user_id  = NULL WHERE archived_by_user_id  IN (SELECT user_id FROM tu);
UPDATE team_managers            SET removed_by_user_id   = NULL WHERE removed_by_user_id   IN (SELECT user_id FROM tu);
UPDATE team_members             SET removed_by_user_id   = NULL WHERE removed_by_user_id   IN (SELECT user_id FROM tu);
UPDATE teams                    SET deleted_by_user_id   = NULL WHERE deleted_by_user_id   IN (SELECT user_id FROM tu);

-- ===== Usuários =====
DELETE FROM email_messages      WHERE user_id IN (SELECT user_id FROM tu);
DELETE FROM email_verifications WHERE user_id IN (SELECT user_id FROM tu);
DELETE FROM password_resets     WHERE user_id IN (SELECT user_id FROM tu);
DELETE FROM users               WHERE user_id IN (SELECT user_id FROM tu);

\echo '== Conferência (tudo deve ser 0)'
SELECT (SELECT count(*) FROM users WHERE lower(email) = ANY (string_to_array(lower(replace(:'emails', ' ', '')), ','))) AS usuarios,
       (SELECT count(*) FROM companies WHERE company_id IN (SELECT company_id FROM tc)) AS empresas;

COMMIT;
