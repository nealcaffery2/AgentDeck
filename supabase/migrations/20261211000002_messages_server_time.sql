-- Clients poll by "at", so it must come from one clock and move forward on edits (a streamed reply is re-sent as it grows).
create function public.stamp_message_time() returns trigger language plpgsql set search_path = '' as $$
begin new.at := now(); return new; end $$;
create trigger messages_at before insert or update on public.messages for each row execute function public.stamp_message_time();
revoke execute on function public.stamp_message_time() from public, anon, authenticated;
