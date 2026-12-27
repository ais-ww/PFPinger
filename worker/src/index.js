const DISCORD = "https://discord.com/api/v10";
const MAX_TEXT = 1000;
const USERNAME = /^[a-z0-9._]{2,32}$/;
const SNOWFLAKE = /^\d{17,20}$/;
const LINK = /https?:\/\/|www\.|discord\.gg|discord\.com\/invite/i;

const json = (body, status = 200, headers = {}) =>
  new Response(JSON.stringify(body), {
    status,
    headers: { "content-type": "application/json", ...headers },
  });

const discord = (env, path, init = {}) =>
  fetch(DISCORD + path, {
    ...init,
    headers: {
      Authorization: `Bot ${env.DISCORD_TOKEN}`,
      "Content-Type": "application/json",
      "User-Agent": "DiscordBot (https://github.com/ais-ww/PFPinger, 0.1)",
    },
  });

async function findUser(url, env) {
  const name = (url.searchParams.get("name") ?? "").toLowerCase();
  if (!USERNAME.test(name)) return json({ error: "bad_request" }, 400);

  const response = await discord(
    env,
    `/guilds/${env.GUILD_ID}/members/search?limit=1000&query=${encodeURIComponent(name)}`,
  );
  if (!response.ok) return json({ error: "discord_error" }, 502);

  const members = await response.json();
  const match = members.find((m) => m.user.username.toLowerCase() === name);
  return match ? json({ id: match.user.id }) : json({ error: "not_in_server" }, 404);
}

async function emoji(env) {
  const app = await discord(env, "/applications/@me");
  if (!app.ok) return json({ error: "discord_error" }, 502);

  const { id } = await app.json();
  const list = await discord(env, `/applications/${id}/emojis`);
  if (!list.ok) return json({ error: "discord_error" }, 502);

  const { items } = await list.json();
  const map = Object.fromEntries(items.map((e) => [e.name, `<:${e.name}:${e.id}>`]));
  return json(map, 200, { "cache-control": "public, max-age=300" });
}

async function send(request, env) {
  let body;
  try {
    body = await request.json();
  } catch {
    return json({ error: "bad_request" }, 400);
  }

  const { userId, text } = body ?? {};
  if (
    typeof userId !== "string" ||
    !SNOWFLAKE.test(userId) ||
    typeof text !== "string" ||
    text.length < 1 ||
    text.length > MAX_TEXT ||
    LINK.test(text)
  ) {
    return json({ error: "bad_request" }, 400);
  }

  if (!(await env.USER_LIMITER.limit({ key: userId })).success) {
    return json({ error: "rate_limited" }, 429);
  }

  const member = await discord(env, `/guilds/${env.GUILD_ID}/members/${userId}`);
  if (member.status === 404) return json({ error: "not_in_server" }, 403);
  if (!member.ok) return json({ error: "discord_error" }, 502);

  const opened = await discord(env, "/users/@me/channels", {
    method: "POST",
    body: JSON.stringify({ recipient_id: userId }),
  });
  if (!opened.ok) return json({ error: "discord_error" }, 502);

  const channel = await opened.json();
  const sent = await discord(env, `/channels/${channel.id}/messages`, {
    method: "POST",
    body: JSON.stringify({ content: text, allowed_mentions: { parse: [] } }),
  });
  if (sent.ok) return json({ ok: true });

  const failure = await sent.json().catch(() => ({}));
  return failure.code === 50007
    ? json({ error: "dm_closed" }, 403)
    : json({ error: "discord_error" }, 502);
}

export default {
  async fetch(request, env) {
    const ip = request.headers.get("CF-Connecting-IP") ?? "unknown";
    if (!(await env.IP_LIMITER.limit({ key: ip })).success) {
      return json({ error: "rate_limited" }, 429);
    }

    const url = new URL(request.url);
    if (request.method === "GET" && url.pathname === "/user") return findUser(url, env);
    if (request.method === "GET" && url.pathname === "/emoji") return emoji(env);
    if (request.method === "POST" && url.pathname === "/send") return send(request, env);
    return json({ error: "not_found" }, 404);
  },
};
