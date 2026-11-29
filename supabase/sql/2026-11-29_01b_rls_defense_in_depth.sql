-- OPCIONAL — defesa em profundidade.
-- SÓ APLICAR depois de confirmar que o utilizador do DATABASE_URL do backend é `postgres`
-- (ou `postgres.<project-ref>` no pooler). Esse role é dono das tabelas e tem bypassrls,
-- por isso RLS sem policy não o afeta. Com qualquer outro role o backend deixaria de ver dados.
--
-- Hoje finance/tasks não estão expostos na Data API e anon/authenticated não têm USAGE,
-- mas com isto nada vaza se alguém expuser estes schemas no futuro.

begin;

alter table finance.accounts         enable row level security;
alter table finance.budget           enable row level security;
alter table finance.planning_items   enable row level security;
alter table finance.rates            enable row level security;
alter table finance.transactions     enable row level security;
alter table tasks.tasks              enable row level security;
alter table tasks.task_recurrences   enable row level security;

commit;
