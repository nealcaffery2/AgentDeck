-- The membership helper cannot see a row inserted in the same statement, so creating a space and reading it back failed.
drop policy "spaces visible to public, owner and members" on public.spaces;
create policy "spaces visible to public, owner and members" on public.spaces for select to authenticated
  using (public or owner = (select auth.uid()) or public.can_access_space(id));
