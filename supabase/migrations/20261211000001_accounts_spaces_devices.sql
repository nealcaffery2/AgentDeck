-- AgentDeck accounts: GitHub-backed profiles, shared chats and agents ("spaces"), public devices and borrow requests.
create table public.profiles (
  id uuid primary key references auth.users on delete cascade,
  github_login text not null unique,
  name text not null default '',
  avatar_url text not null default '',
  created_at timestamptz not null default now()
);

create table public.spaces (
  id uuid primary key default gen_random_uuid(),
  owner uuid not null default auth.uid() references public.profiles on delete cascade,
  kind text not null check (kind in ('project', 'agent')),
  name text not null check (length(name) between 1 and 120),
  description text not null default '' check (length(description) <= 2000),
  public boolean not null default false,
  agent jsonb check (agent is null or octet_length(agent::text) < 100000),
  created_at timestamptz not null default now()
);
create index spaces_owner_idx on public.spaces (owner);

create table public.space_members (
  space_id uuid not null references public.spaces on delete cascade,
  user_id uuid not null default auth.uid() references public.profiles on delete cascade,
  joined_at timestamptz not null default now(),
  primary key (space_id, user_id)
);
create index space_members_user_idx on public.space_members (user_id);

-- One row per chat entry; id is the entry id so re-uploads are idempotent.
create table public.messages (
  id text primary key check (length(id) between 8 and 64),
  space_id uuid not null references public.spaces on delete cascade,
  author uuid not null default auth.uid() references public.profiles on delete cascade,
  entry jsonb not null check (octet_length(entry::text) < 400000),
  at timestamptz not null default now()
);
create index messages_space_at_idx on public.messages (space_id, at);
create index messages_author_idx on public.messages (author);

create table public.devices (
  id uuid primary key default gen_random_uuid(),
  owner uuid not null default auth.uid() references public.profiles on delete cascade,
  machine text not null check (length(machine) between 1 and 80),
  name text not null check (length(name) between 1 and 80),
  specs jsonb not null default '{}' check (octet_length(specs::text) < 20000),
  public boolean not null default false,
  last_seen timestamptz not null default now(),
  unique (owner, machine)
);

create table public.borrow_requests (
  id uuid primary key default gen_random_uuid(),
  device_id uuid not null references public.devices on delete cascade,
  requester uuid not null default auth.uid() references public.profiles on delete cascade,
  task text not null check (length(task) between 1 and 2000),
  model text not null default '' check (length(model) <= 200),
  status text not null default 'pending' check (status in ('pending', 'approved', 'denied', 'ended')),
  grant_url text,
  grant_key text,
  created_at timestamptz not null default now(),
  decided_at timestamptz
);
create index borrow_requests_device_idx on public.borrow_requests (device_id);
create index borrow_requests_requester_idx on public.borrow_requests (requester);

create function public.can_access_space(sid uuid) returns boolean
language sql stable security definer set search_path = '' as $$
  select exists (
    select 1 from public.spaces s
    where s.id = sid and (s.public or s.owner = (select auth.uid())
      or exists (select 1 from public.space_members m where m.space_id = sid and m.user_id = (select auth.uid()))));
$$;

alter table public.profiles enable row level security;
alter table public.spaces enable row level security;
alter table public.space_members enable row level security;
alter table public.messages enable row level security;
alter table public.devices enable row level security;
alter table public.borrow_requests enable row level security;

create policy "profiles readable when signed in" on public.profiles for select to authenticated using (true);
create policy "own profile editable" on public.profiles for update to authenticated using (id = (select auth.uid())) with check (id = (select auth.uid()));

create policy "spaces visible to public, owner and members" on public.spaces for select to authenticated using (public.can_access_space(id));
create policy "create own spaces" on public.spaces for insert to authenticated with check (owner = (select auth.uid()));
create policy "owner edits spaces" on public.spaces for update to authenticated using (owner = (select auth.uid())) with check (owner = (select auth.uid()));
create policy "owner deletes spaces" on public.spaces for delete to authenticated using (owner = (select auth.uid()));

create policy "members see memberships" on public.space_members for select to authenticated
  using (user_id = (select auth.uid()) or exists (select 1 from public.spaces s where s.id = space_id and s.owner = (select auth.uid())));
create policy "join public spaces or owner adds" on public.space_members for insert to authenticated
  with check (exists (select 1 from public.spaces s where s.id = space_id and (s.owner = (select auth.uid()) or (s.public and user_id = (select auth.uid())))));
create policy "leave or owner removes" on public.space_members for delete to authenticated
  using (user_id = (select auth.uid()) or exists (select 1 from public.spaces s where s.id = space_id and s.owner = (select auth.uid())));

create policy "read messages in reachable spaces" on public.messages for select to authenticated using (public.can_access_space(space_id));
create policy "post own messages" on public.messages for insert to authenticated with check (author = (select auth.uid()) and public.can_access_space(space_id));
create policy "edit own messages" on public.messages for update to authenticated using (author = (select auth.uid())) with check (author = (select auth.uid()));

create policy "public devices and own devices" on public.devices for select to authenticated using (public or owner = (select auth.uid()));
create policy "register own devices" on public.devices for insert to authenticated with check (owner = (select auth.uid()));
create policy "update own devices" on public.devices for update to authenticated using (owner = (select auth.uid())) with check (owner = (select auth.uid()));
create policy "delete own devices" on public.devices for delete to authenticated using (owner = (select auth.uid()));

create policy "requester and device owner see requests" on public.borrow_requests for select to authenticated
  using (requester = (select auth.uid()) or exists (select 1 from public.devices d where d.id = device_id and d.owner = (select auth.uid())));
create policy "ask to borrow a public device" on public.borrow_requests for insert to authenticated
  with check (requester = (select auth.uid()) and status = 'pending' and grant_url is null and grant_key is null
    and exists (select 1 from public.devices d where d.id = device_id and d.public and d.owner <> (select auth.uid())));

-- Only the device owner decides; the grant (URL + pairing key) is visible to the requester and the owner only.
create function public.decide_borrow(request uuid, approve boolean, url text default null, key text default null) returns void
language plpgsql security definer set search_path = '' as $$
begin
  update public.borrow_requests r set
    status = case when approve then 'approved' else 'denied' end,
    grant_url = case when approve then url end,
    grant_key = case when approve then key end,
    decided_at = now()
  where r.id = request and r.status = 'pending'
    and exists (select 1 from public.devices d where d.id = r.device_id and d.owner = (select auth.uid()));
  if not found then raise exception 'Request not found, already decided, or not your device'; end if;
end $$;

create function public.end_borrow(request uuid) returns void
language plpgsql security definer set search_path = '' as $$
begin
  update public.borrow_requests r set status = 'ended', grant_key = null, decided_at = coalesce(r.decided_at, now())
  where r.id = request and r.status in ('pending', 'approved')
    and (r.requester = (select auth.uid()) or exists (select 1 from public.devices d where d.id = r.device_id and d.owner = (select auth.uid())));
  if not found then raise exception 'Request not found or already ended'; end if;
end $$;

revoke execute on function public.decide_borrow(uuid, boolean, text, text) from public, anon;
revoke execute on function public.end_borrow(uuid) from public, anon;
revoke execute on function public.can_access_space(uuid) from public, anon;
grant execute on function public.decide_borrow(uuid, boolean, text, text) to authenticated;
grant execute on function public.end_borrow(uuid) to authenticated;
grant execute on function public.can_access_space(uuid) to authenticated;
