// Trades a GitHub token (from AgentDeck's GitHub sign-in or gh) for an AgentDeck session.
// The token is checked against GitHub and never stored. No GitHub OAuth app is needed.
import { createClient } from "jsr:@supabase/supabase-js@2";

const json = (body: unknown, status = 200) =>
  new Response(JSON.stringify(body), { status, headers: { "Content-Type": "application/json" } });

Deno.serve(async (req) => {
  if (req.method !== "POST") return json({ error: "POST only" }, 405);
  const { github_token } = await req.json().catch(() => ({}));
  if (typeof github_token !== "string" || github_token.length < 10 || github_token.length > 400) return json({ error: "github_token required" }, 400);

  const gh = await fetch("https://api.github.com/user", {
    headers: { Authorization: `Bearer ${github_token}`, "User-Agent": "AgentDeck", Accept: "application/vnd.github+json" },
  });
  if (!gh.ok) return json({ error: "GitHub rejected this token. Sign in to GitHub again in AgentDeck." }, 401);
  const user = await gh.json();
  if (typeof user.id !== "number" || typeof user.login !== "string") return json({ error: "GitHub returned no account" }, 502);

  const url = Deno.env.get("SUPABASE_URL")!;
  const admin = createClient(url, Deno.env.get("SUPABASE_SERVICE_ROLE_KEY")!, { auth: { persistSession: false } });
  // Keyed by the numeric GitHub id, so a renamed GitHub account keeps its AgentDeck account.
  const email = `${user.id}@users.noreply.github.com`;
  const meta = { github_id: user.id, login: user.login, name: user.name ?? user.login, avatar_url: user.avatar_url ?? "" };
  const created = await admin.auth.admin.createUser({ email, email_confirm: true, user_metadata: meta });
  if (created.error && !/already/i.test(created.error.message)) return json({ error: created.error.message }, 500);

  const link = await admin.auth.admin.generateLink({ type: "magiclink", email });
  if (link.error) return json({ error: link.error.message }, 500);
  const anon = createClient(url, Deno.env.get("SUPABASE_ANON_KEY")!, { auth: { persistSession: false } });
  const verified = await anon.auth.verifyOtp({ type: "magiclink", token_hash: link.data.properties.hashed_token });
  if (verified.error || !verified.data.session || !verified.data.user) return json({ error: verified.error?.message ?? "No session" }, 500);

  const id = verified.data.user.id;
  const profile = await admin.from("profiles").upsert({ id, github_login: user.login, name: meta.name, avatar_url: meta.avatar_url }).select().single();
  if (profile.error) return json({ error: profile.error.message }, 500);

  const s = verified.data.session;
  return json({ access_token: s.access_token, refresh_token: s.refresh_token, expires_at: s.expires_at, user_id: id, login: user.login, name: meta.name, avatar_url: meta.avatar_url });
});
