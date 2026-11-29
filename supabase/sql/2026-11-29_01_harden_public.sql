-- Hardening da Data API (schema public)
-- Aplicar no SQL Editor do Supabase (projeto HomeManager). Idempotente.
--
-- Contexto: public."__EFMigrationsHistory" estava sem RLS e com ALL para anon/authenticated,
-- legível (e, pelos grants, gravável) por qualquer pessoa com a chave anon.
-- Nenhum cliente (Web/Mobile) acede a tabelas via supabase-js; o backend liga como postgres
-- (dono da tabela, bypassrls), por isso nada quebra.

begin;

alter table public."__EFMigrationsHistory" enable row level security;
revoke all on table public."__EFMigrationsHistory" from anon, authenticated;

-- Objetos novos criados por postgres em public deixam de nascer abertos a anon/authenticated
alter default privileges for role postgres in schema public revoke all     on tables    from anon, authenticated;
alter default privileges for role postgres in schema public revoke all     on sequences from anon, authenticated;
alter default privileges for role postgres in schema public revoke execute on functions from anon, authenticated;

commit;

-- Validação (esperado: false em todas as colunas de privilégio, rls = true):
-- select c.relrowsecurity as rls,
--        has_table_privilege('anon', c.oid, 'SELECT') as anon_select,
--        has_table_privilege('anon', c.oid, 'INSERT') as anon_insert,
--        has_table_privilege('authenticated', c.oid, 'SELECT') as auth_select
--   from pg_class c where c.oid = 'public."__EFMigrationsHistory"'::regclass;
