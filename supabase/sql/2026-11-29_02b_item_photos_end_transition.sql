-- Fim da transição do bucket item-photos.
-- SÓ APLICAR depois de as versões novas do Mobile e do Web (upload em "<household_id>/...")
-- estarem publicadas e em uso. A partir daqui, apps antigos deixam de conseguir enviar fotos.
-- As fotos legadas em "items/..." continuam legíveis (regra de leitura não muda).

begin;

drop policy if exists "item-photos: upload to own household" on storage.objects;

create policy "item-photos: upload to own household"
  on storage.objects for insert to authenticated
  with check (
    bucket_id = 'item-photos'
    and private.is_household_member(private.photo_household(name))
  );

commit;
