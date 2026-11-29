-- Bucket item-photos: isolamento por household
-- Aplicar no SQL Editor do Supabase (projeto HomeManager), como postgres. Idempotente.
--
-- Antes: SELECT para `public` (incluindo anon) em todo o bucket; qualquer pessoa com a chave anon
-- baixava qualquer foto. INSERT para qualquer autenticado em qualquer caminho; sem limites.
--
-- Depois:
--   * caminho novo:  <household_id>/<ficheiro>  → só membros do household leem/enviam/apagam
--   * legado:        items/<ficheiro>           → lê quem enviou ou membro do household do item que
--                                                 referencia a foto; apaga só quem enviou
--   * anon não lê nada; ninguém sobrescreve (sem policy de UPDATE)
--   * limite 10 MB e só imagens
--
-- Segurança do legado depende do backend (HouseholdScope.PhotoPathAllowedAsync, já em produção):
-- um item só pode apontar para "items/..." se o objeto foi enviado pelo próprio utilizador.
--
-- TRANSIÇÃO: o INSERT ainda aceita "items/%" para os apps antigos. Remover com
-- 2026-11-29_02b_item_photos_end_transition.sql depois de o Mobile/Web novos estarem publicados.

begin;

create schema if not exists private;   -- não exposto na Data API
revoke all on schema private from public, anon;
grant usage on schema private to authenticated;

create or replace function private.is_household_member(p_household_id uuid)
returns boolean
language sql stable security definer
set search_path = ''
as $$
  select exists (
    select 1 from shared.household_users hu
    where hu.household_id = p_household_id
      and hu.user_id = auth.uid()
  );
$$;

-- 1º segmento do caminho como household_id; null se não for UUID (caminho legado)
create or replace function private.photo_household(p_name text)
returns uuid
language sql immutable
set search_path = ''
as $$
  select case
    when split_part(p_name, '/', 1) ~* '^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$'
      then split_part(p_name, '/', 1)::uuid
  end;
$$;

create or replace function private.can_read_item_photo(p_name text, p_owner uuid)
returns boolean
language sql stable security definer
set search_path = ''
as $$
  select case
    when private.photo_household(p_name) is not null
      then private.is_household_member(private.photo_household(p_name))
    else
      p_owner = auth.uid()
      or exists (
        select 1
        from inventory.items i
        join shared.household_users hu on hu.household_id = i.household_id
        where i.photo_url = p_name
          and hu.user_id = auth.uid()
      )
  end;
$$;

revoke all on function private.is_household_member(uuid)         from public, anon;
revoke all on function private.photo_household(text)             from public, anon;
revoke all on function private.can_read_item_photo(text, uuid)   from public, anon;
grant execute on function private.is_household_member(uuid)       to authenticated;
grant execute on function private.photo_household(text)           to authenticated;
grant execute on function private.can_read_item_photo(text, uuid) to authenticated;

-- Policies antigas
drop policy if exists "Public can view photos 13j4whn_0"         on storage.objects;
drop policy if exists "Authenticated users can upload 13j4whn_0" on storage.objects;
drop policy if exists "Users can delete own photos 13j4whn_0"    on storage.objects;
drop policy if exists "Users can delete own photos 13j4whn_1"    on storage.objects;

-- Policies novas (drop antes para o script ser idempotente)
drop policy if exists "item-photos: read by household"       on storage.objects;
drop policy if exists "item-photos: upload to own household" on storage.objects;
drop policy if exists "item-photos: delete by household"     on storage.objects;

create policy "item-photos: read by household"
  on storage.objects for select to authenticated
  using (bucket_id = 'item-photos' and private.can_read_item_photo(name, owner));

create policy "item-photos: upload to own household"
  on storage.objects for insert to authenticated
  with check (
    bucket_id = 'item-photos'
    and (
      private.is_household_member(private.photo_household(name))
      or name like 'items/%'   -- TRANSIÇÃO: removida pelo script 02b
    )
  );

create policy "item-photos: delete by household"
  on storage.objects for delete to authenticated
  using (
    bucket_id = 'item-photos'
    and (
      private.is_household_member(private.photo_household(name))
      or (private.photo_household(name) is null and owner = auth.uid())
    )
  );

-- Sem policy de UPDATE: nenhum objeto pode ser sobrescrito.

update storage.buckets
   set file_size_limit    = 10485760,  -- 10 MB (maior foto atual: ~5,4 MB)
       allowed_mime_types = array['image/jpeg', 'image/jpg', 'image/png', 'image/webp', 'image/heic', 'image/heif']
 where id = 'item-photos';

commit;

-- Validação (esperado: 3 policies "item-photos: ...", bucket com limite e MIME):
-- select policyname, cmd, roles from pg_policies where schemaname = 'storage' and tablename = 'objects';
-- select id, public, file_size_limit, allowed_mime_types from storage.buckets where id = 'item-photos';
