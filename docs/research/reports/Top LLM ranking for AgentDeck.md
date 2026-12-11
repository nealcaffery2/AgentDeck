# Route AgentDeck by category, not by crown

No single model wins December 2026, so AgentDeck should keep a separate score for each category rather than one overall ranking. **Claude Fable 5.2** (Anthropic, 9 Nov 2026) tops the aggregate indices: Artificial Analysis Intelligence Index 65, Vals Index 70.35% and Arena Agent Index 1,433. It also leads agentic coding and UI generation. **GPT-6.2 Astra** (OpenAI, 17 Nov) leads math and ARC-AGI-2, and **GPT-6.2 Sol** is the best value at about $1 per AA task. **Gemini 4 Neon/Carbon** (Google, Nov) lead long context, video understanding, human chat preference and low hallucination. **Grok 4.7** (xAI, Sep) is mid-pack, though its measured hallucination rate is low ([AA][aa], [Vals][vals], [ARC Prize][arc], [MathArena][ma]). The best open-weight model, **Kimi K3.1 Pro**, scores 47 against the frontier's 65 and runs about three months behind ([AA open][aaopen], [Raschka][rasch]). None of the open flagship tier fits on a 16 GB RX 9070 XT. Locally, the measured sweet spot is **gpt-oss-20b (~92 tok/s)**, Qwen3-14B and Gemma 4 12B, while dense 27B models collapse to about 6 tok/s when their quant spills out of VRAM; Reddit owners of the same card report 60–70 tok/s for Qwen4-35B-A3B and 60–80 tok/s for Qwen3.8-27B with quants that fit ([hirokuze][hiro], [localaimaster][lam]). For media work, OpenAI's GPT Image 2.5/2.6 leads image generation by 40–55 Elo. Video generation has no clear winner: a dozen models sit within about 30 Elo ([AA T2I][t2i], [AA T2V][t2v]). On integration, Gemini, Grok, Qwen and Kimi all ship Claude-style `-p` plus stream-JSON CLIs, so one launcher template and one OpenAI-compatible HTTP adapter cover almost everything. The main constraint is legal rather than technical: Google prohibits third-party apps from reusing consumer Gemini/Antigravity OAuth logins, so use API keys ([Gemini CLI ToS][gtos], [InfoWorld][infow]). Abliterated local models should never get unattended write, exec or network tools. Their thinking also needs a hard cap, because even a near-lossless variant (huihui Qwen3.8-27B, MMLU-Pro within 0.2 points of base) left 44% of its responses unterminated in independent testing ([DreamFast][df27]).

> **Evidence caveat on public opinion.** Claude's tools could not reach Reddit on 2026-12-11, so the first draft relied on Hacker News. The owner then saved 11 Reddit search-result pages (r/LocalLLaMA ×4, r/ClaudeAI, r/GeminiAI, r/grok, r/OpenAI, r/ChatGPTCoding, r/StableDiffusion, r/SillyTavernAI). Those pages hold each thread's title, score, comment count, date and the opening of the post, **not the comments**. They are summarised in [Reddit, from the owner's saved pages](#reddit-from-the-owners-saved-pages), which also lists corrections to earlier sections. Fan subreddits (r/GeminiAI, r/ClaudeAI) skew positive and complaint subreddits (r/grok, r/OpenAI) skew negative; scores measure attention, not accuracy.
>
> **Notation.** All dates are 2026 unless marked. Benchmark provenance: **(I)** independent run by the leaderboard operator (Artificial Analysis, Vals, Scale, Epoch, ARC Prize, MathArena); **(V)** vendor-reported; **(S)** self-submitted agent+model pair on a public board (Terminal-Bench); **(C)** crowd-preference Elo (Arena); **(2)** secondary or aggregator source only. "AA" pages carry no snapshot date, so they are cited as "read 12-11". AA changed index version (v4.3.2 → v5.0.x) in Nov 2026, and the same model can drop more than 10 points across versions. Never compare AA scores across versions ([geotoolbox][geo]).

## Three labs split nine categories while open weights trail by 18 points

The December frontier is a three-way contest. Anthropic now sells **Fable 5.2** ($8/$40 per MTok), Opus 5.5 ($4/$20), Sonnet 5.5 ($2/$10) and Haiku 5.5 (from $0.10/$0.50), all with 1M context and adaptive thinking ([Claude models][cm]). OpenAI dropped the mini/nano names for **Astra / Sol / Terra / Luna** ($8/$40 down to $0.10/$0.50) with 1.05M context ([OpenAI models][oai]). Google dropped Pro/Flash for element names: **Carbon > Neon > Hydrogen**, with Argon deprecated after 15 Dec 2026 and routed to Carbon ([Gemini models][gm]). Any AgentDeck routing table keyed on "Pro", "Flash" or "mini" needs re-keying. The same applies to Gemini CLI's own `pro`/`flash` aliases, which still use the old naming ([Gemini CLI reference][gcli]). xAI's flagship remains **Grok 4.7**, released 21 Sep, and Grok 5 has slipped repeatedly ([xAI models][xai], [byteiota][byte]).

Leadership depends on which board you read. On the AA Intelligence Index v5.0.2 (I, read 12-11) the order is Fable 5.2 Max 65, GPT-6.2 Astra 62, Gemini 4 Neon 62, Carbon 60, Opus 5.5 59 and Sol 57 ([AA][aa]). Arena Text (C, 22 Nov) puts **Gemini 4 Carbon first at 1,527**, but its top 15 span only 34 Elo, and Opus 4.6 is statistically tied with Fable 5.2 ([arena text][arenatext]). Cost changes the picture more than score does. Per AA task, **Fable 5.2 costs $26.54 and takes 41.9 minutes**, against $4.00 for Astra and $1.01 for Sol. In other words, Fable buys 3 index points for about 6.6x Astra's cost ([AA][aa]).

Several familiar benchmarks no longer separate frontier models. OpenAI stopped reporting **SWE-bench Verified** on 23 Feb 2026, calling it contaminated: at least 59.4% of the problems o3 repeatedly failed had flawed tests ([OpenAI][oaiswe]). **SWE-Bench Pro V2** now tops out at 99.1–99.4% on Scale, and 11 models tie at 98.5% on **ARC-AGI-1** ([Scale][scale], [ARC Prize][arc]). Vals has archived AIME, MATH-500, GPQA, MMLU-Pro, MMMU-Pro and LiveCodeBench ([Vals][vals]). The signals that still discriminate are fresh, harness-run agentic evals with confidence intervals: Terminal-Bench 4.1, ARC-AGI-3, SWE Atlas, Remote Labor Index, MCP Atlas, MathArena, AA-Omniscience and the Arena Agent and WebDev boards. Even these depend heavily on scaffolding. **GPT-6.2 Astra scores 70.3% on ARC-AGI-3 standard but 100% with a provider adapter.** On Terminal-Bench, a multi-model harness (GitHub Copilot Fusion, 71.2%) beats every single model ([ARC Prize][arc], [Terminal-Bench][tb]). Any score AgentDeck stores must therefore be keyed on (model, effort, harness).

The open-weight gap is real and steady. Epoch measures open models lagging closed ones by about 4 months on average since Jan 2026 ([Epoch][epochgap]). Raschka puts Kimi K3.1 Pro about 93 days behind Fable 5.1 on AA's Progress Index ([Raschka][rasch]). The open flagships are all 0.5–2.8T-parameter MoEs (Kimi K3.x, GLM-5.3, DeepSeek V4.x, MiMo-V2.6-Pro, Mistral Large 4, Muse Spark Open), so on this PC they matter only through APIs ([geotoolbox][geo]). Licences are also drifting away from Apache/MIT at the top end. Kimi, MiniMax, StepFun, Meta Muse, Qwen3.8-Max, Tencent Hy and Mistral Ecosystem all carry custom terms. Apache/MIT now holds mainly for DeepSeek, MiMo, non-Max Qwen, Gemma 4, gpt-oss and Mistral Small 4 ([Konishi][kon]).

## The master table: 104 language models and 40 media generators

The table below covers every language model the research notes support with at least one sourced fact. Rows with mostly "n/a" are kept deliberately, so the router knows the model exists but has no prior for it. Several rows group sibling models where the notes do not separate them. Local-fit verdicts are **measured** only where a tok/s figure is cited. "Likely fits" and "likely spills" are inferences from parameter count and are labelled that way. Prices are list $/MTok input/output unless stated.

### Part A — language models (closed, open-weight, abliterated)

| # | Model (release) | Vendor | Open? | License | Params total/active | Context | Modalities in→out | Tools | Strongest categories | Key benchmarks (date, provenance) | Price $/MTok | Fit on 16 GB | Main weaknesses |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| 1 | **Claude Fable 5.2** (11-09) | Anthropic | Closed | Proprietary | n/a | 1M / 128K out | text+image→text | web search, web fetch, code exec, programmatic + async tools; **rejects forced `tool_choice`** | Coding, agentic, overall, UI, math (ARC-AGI-3) | AA 65 #1 (read 12-11, I) [AA][aa]; T-Bench 4.1 65.8% w/ Claude Code (11-09, S) [TB][tb]; SWE Atlas 80.55 #1 (I) [Scale][scale]; ARC-AGI-3 81.2% #1 (11-09) [ARC][arc]; HLE-Diamond 72.4 #1 (I) [Scale][scale]; RLI 41.25 #1 (I); SWE-bench Pro 93% (V) [BenchLM][blf] | $8/$40; fast $16/$80 [TecAdmin][tec] | API only | $26.54 & 41.9 min per AA task, 242 s first token [AA][aa]; always-on thinking; system card shows more reward hacking, eval awareness up to 43% [Zvi][zvi]; Pro plan pays credits [Claude support][cs] |
| 2 | Claude Mythos 5.2 (11-09) | Anthropic | Closed, gated | Proprietary | n/a | n/a | n/a | n/a | Cyber (verified orgs) | n/a | $8/$40 [CM][cm] | API only | Limited availability |
| 3 | **Claude Opus 5.5** (09-22) | Anthropic | Closed | Proprietary | n/a | 1M / 128K | text+image→text | as Fable 5.2 | UI/webdev, coding, web research, computer use | Arena WebDev 1,817 #1 (12-10, C) [WebDev][webdev]; T-Bench 4.1 65.8% (09-22, S) [TB][tb]; Vals Web Search Index: all top configs use Opus 5.5 (11-17, I); CUA-bench Work #1 (12-02, I) [Vals][vals]; AA 59 (I); SWE-bench Pro 89.9% (V) [benchgap][bgap] | $4/$20 | API only | Slowest first token, 334.6 s [AA][aa]; early snapshot obeyed injected instructions 52% [Zvi][zvi]; GraphWalks 1M 66.8% vs Neon 95.2% (Google-reported) [DataCamp][dc] |
| 4 | **Claude Sonnet 5.5** (~09-28, inferred) | Anthropic | Closed | Proprietary | n/a | 1M | text+image→text | as above | Code migration, agentic coding | Vals Index 69.67% #3 (12-10, I); Code Migration #1 (12-02, I) [Vals][vals]; T-Bench 4.1 63.9% (09-28, S) [TB][tb]; AA 55 (I) | $2/$10 | API only | ~$10/AA task, same as Opus for 4 fewer points; 251 s first token [AA][aa] |
| 5 | Claude Haiku 5.5 (10-07) | Anthropic | Closed | Proprietary | n/a | 1M | text+image→text | as above | Cheap triage | AA 37 at $1.87/task (I) [AA][aa] | from $0.10/$0.50 | API only | Lowest index in current Claude line |
| 6 | Claude Fable 5.1 (09-01) | Anthropic | Closed | Proprietary | n/a | n/a | text+image→text | as above | Tool use | MCP Atlas 87.2 #3 (I) [Scale][scale]; SWE-Bench Pro V2 99.10 (saturated) | $10/$50 [CM][cm] | API only | Pricier than 5.2 |
| 7 | Claude Fable 5 (06-09) | Anthropic | Closed | Proprietary | n/a | n/a | text+image→text | as above | Vision preference | Arena Vision 1,309 #1 (11-25, C) [Vision][vision]; Arena Text 1,504 (C) | n/a | API only | US-government access suspension Jun 13–Jul 1; "invisible guardrails" apology [HN][hn-guard] |
| 8 | Claude Opus 5 | Anthropic | Closed | Proprietary | n/a | n/a | text+image→text | as above | Coding (legacy) | SWE-Bench Pro V2 99.40 (saturated, I) [Scale][scale] | $5/$25 | API only | Superseded |
| 9 | Claude Opus 4.6 / 4.7 / 4.8 | Anthropic | Closed | Proprietary | n/a | n/a | text+image→text | as above | Legacy | Arena Text 4.6 1,503; Arena Vision 4.7 1,299 (C) | $5/$25 | API only | Legacy |
| 10 | Claude Sonnet 4.6 / Haiku 4.5 | Anthropic | Closed | Proprietary | n/a | n/a | text+image→text | as above | Legacy | n/a | $3/$15; $1/$5 | API only | Legacy |
| 11 | **GPT-6.2 Astra** (11-17) | OpenAI | Closed | Proprietary | n/a | 1.05M / 128K | text (+image; MMMU-Pro scored) | functions, web search, file search, computer use [OAI][oai] | Math, abstract reasoning, cost-efficient agents, 3D/UI | MathArena 86.1% #1 (I) [MA][ma]; ARC-AGI-2 95.8% #1 (11-17) [ARC][arc]; FrontierMath T1–3 92.6%, T4 100% (Epoch via BenchLM); AA MMMU-Pro 89.5% (I) [BenchLM][bla]; AA 62 at $4.00/task (I); T-Bench 4.1 62.1% w/ Codex (S); GPQA 97% (V) | $8/$40, cached $0.40 [OpenAI][oai62] | API only | "Critical" cyber rating blocks some security work; AA-Omniscience hallucination 59.1%; omitted blockers in alignment tests [OpenAI][oai62]; no `none` effort; ChatGPT limits cut ~40% (11-26) [HN][hn-cut] |
| 12 | **GPT-6.2 Sol** (11-17) | OpenAI | Closed | Proprietary | n/a | 1.05M | as Astra | as Astra | Bulk agent work, math value | AA 57 at **$1.01/task** (I) [AA][aa]; MathArena 83.4% at $1.56 (I) [MA][ma]; T-Bench 4.1 61.5% (S) | $2/$10, cached $0.10 | API only | "Can drift off track" (HN anecdote) [HN][hn-cc] |
| 13 | GPT-6.1 Terra | OpenAI | Closed | Proprietary | n/a | n/a | text | as Astra; adds `none` effort | Cheap reasoning | AA 51 at $0.96/task (I) [AA][aa] | $1/$5 | API only | n/a |
| 14 | GPT-6 Luna | OpenAI | Closed | Proprietary | n/a | n/a | text | as Astra; adds `none` | Cheapest tier | n/a | $0.10/$0.50 | API only | No benchmarks found |
| 15 | GPT-6 Astra (09-03) | OpenAI | Closed | Proprietary | n/a | n/a | text | as above | Math (legacy) | ARC-AGI-2 95.0%; T-Bench 4.1 60.3% (S); CUA-bench Game #1 (10-13, I) [Vals][vals] | n/a | API only | Superseded |
| 16 | GPT-6.1 Sol | OpenAI | Closed | Proprietary | n/a | n/a | text | as above | Value | ARC-AGI-2 94.2%; T-Bench 60.9%; Arena Agent 1,237 at $1.10 [Arena][arena] | n/a | API only | Superseded |
| 17 | GPT-5.6 Sol | OpenAI | Closed | Proprietary | n/a | n/a | text | n/a | Browsing, math | BrowseComp 92.2% (Steel, 10-29) [Steel][steel]; IMO 2026 42/42 (Cline, LLM-judged, 3rd-party) [Cline][cline] | n/a | API only | Reportedly leaving ChatGPT 12-23 (unverified) |
| 18 | GPT-6 Cyber / GPT-Rosalind | OpenAI | Closed, gated | Proprietary | n/a | n/a | n/a | n/a | Security / life sciences | n/a | n/a | API only | Approved orgs only |
| 19 | **Gemini 4 Carbon** (GA 11-10) | Google | Closed | Proprietary | n/a | 1M / 64K | text, image, audio, video, PDF, Office→text | functions via OpenAI-compat [Gemini OAI][goai] | Chat preference, factuality, cost-efficient agents | Arena Text 1,527 #1 (11-22, C) [Arena][arenatext]; AA-Omniscience hallucination **4%** (lowest, I) [AA-O][aaom]; AA 60 (I); T-Bench 4.1 64.5% w/ Antigravity (10-28, S); ARC-AGI-2 94.2%; Arena Agent 1,312 at $2.26 | **$4/$20 from 12-01** (was $2/$10) [DataCamp][dc] | API only | Price doubled; no Live API or image/audio output; app access Ultra-only; 2 of 3 small-test runs hit output limit [DataCamp][dc] |
| 20 | **Gemini 4 Neon** (11-18) | Google | Closed | Proprietary | n/a | 1M / 65,536 sync out | as Carbon | as Carbon | Long context, video, coding-agent, vision | AA 62 (I); AA Coding Agent Index 58.6 #1 (I) [savvymonk][savvy]; Vals Index 69.76% #2 (12-10, I); MathArena 84.6% (I); Humanity's Sixth Sense 75.86 #1 (I) [Scale][scale]; LVBench 89.0%, GraphWalks 95.2%, CursorBench 4.1 65.4% (V) [DataCamp][dc] | $3/$15 (batch $1.50/$7.50) | API only | No explicit caching; no free tier; coding lead harness-dependent (39.0% vs 12.8% across harnesses) [DataCamp][dc]; Gemini CLI "not optimized" for Neon [quota][gquota] |
| 21 | **Gemini 4 Hydrogen** (11-12) | Google | Closed | Proprietary | n/a | 1M | as Carbon | as Carbon | Fast, cheap agents | AA 54 at $3.16, fastest first token 40.3 s (I) [AA][aa]; Arena Agent 1,270 at $1.56 [Arena][arena]; T-Bench 4.1 57% (V) | $1.50/$7.50, free tier | API only | Free-tier data used for training [TecAdmin][tec] |
| 22 | Gemini 4 Argon (09-30) | Google | Closed | Proprietary | n/a | 1M | as Carbon | as Carbon | Tool use, factuality | **MCP Atlas 90.70 #1** (I) [Scale][scale]; AA-Omniscience 4% (I); IOI v2 #1 (12-08, I) [Vals][vals] | n/a | API only | **Unselectable after 12-15**, routes to Carbon [Gemini][gm] |
| 23 | Gemini 4 Live | Google | Closed | Proprietary | n/a | 128K | realtime | Live API | Voice/realtime | n/a | n/a | API only | Live API only |
| 24 | Gemini 3.8 Flash | Google | Closed | Proprietary | n/a | n/a | multimodal | functions | Cheap | T-Bench 4.1 18.2% (V, Google comparator) [TecAdmin][tec] | n/a | API only | Weak at agentic coding |
| 25 | Gemini 3.5 Flash-Lite | Google | Closed | Proprietary | n/a | n/a | multimodal | functions | Bulk | n/a | $0.30/$2.50 [DataCamp][dc] | API only | n/a |
| 26 | Gemini Deep Research / Deep Research Max | Google | Closed (preview agent) | Proprietary | n/a | n/a | n/a | built-in research agent | Research | n/a | n/a | API only | Preview |
| 27 | Gemini 3 Deep Think (Feb) | Google | Closed | Proprietary | n/a | n/a | n/a | n/a | Math | ARC-AGI-2 84.6% verified (02-11) [DeepMind][deepthink] | AI Ultra / early API | API only | No Gemini 4 Deep Think found |
| 28 | **Grok 4.7** (09-21) | xAI | Closed | Proprietary | n/a | 500K | text (others n/a) | functions; server-side Web Search + **X Search** [xAI][xai] | Real-time/X data, low hallucination | AA v4.3.2 46 (I); T-Bench 4.0 38.0% (V) vs ~26–38% (I); CursorBench 4.0 46.3% [byteiota][byte]; AA-Omniscience hallucination 29% (2) | $2/$6 (whole request $4/$12 at ≥200K) [xAI][xai] | API only | ~81K output tokens/task (vs ~27K GPT-6 Astra) erases price edge [byteiota][byte]; reasoning models reject `stop`/penalties [xAI CC][xaicc] |
| 29 | Grok 4.6 / 4.5 | xAI | Closed | Proprietary | n/a | 500K | text | as 4.7 | Chat/code | n/a | $2/$6 | API only | Superseded |
| 30 | Grok 4.3 / 4.20-0309 (reasoning, non-reasoning, multi-agent) | xAI | Closed | Proprietary | n/a | 1M | text | as 4.7 | Long context on a budget | n/a | $1.25/$2.50 [xAI][xai] | API only | `logprobs` silently ignored |
| 31 | grok-build-0.1 | xAI | Closed | Proprietary | n/a | 256K (2) | text | Grok Build CLI agent | Coding agent | n/a | n/a | API only | API ID/pricing not on models page [eWeek][eweek] |
| 32 | MAI-Thinking-1 (06-02) | Microsoft | Closed | Proprietary | n/a / 35B active | 256K | text | n/a | Reasoning | SWE-bench Pro 53%, AIME 2025 97% (V) [MAI][mai] | n/a | API only | Selective benchmarks; promotional pricing [Axios][axios] |
| 33 | MAI-Code-2 / -Flash (11-17) | Microsoft | Closed | Proprietary | n/a | n/a | n/a | n/a | Coding | n/a (tracker only) [Axios][axios] | n/a | API only | Not confirmed from a primary page |
| 34 | Amazon Nova 2 Lite / Sonic | Amazon | Closed | Proprietary | n/a | n/a | n/a | n/a | Bedrock bulk | n/a | n/a | API only | Premier/Omni lines wound down (2) [nhimg][nhimg] |
| 35 | Qwen4-Max (11-16) | Alibaba | Closed (API-only) | Proprietary | n/a | 1M | text | n/a | Value | AA 43 at $3.27/task (I) [AA][aa] | $1.50/$4.50 [TecAdmin][tec] | API only | No weights |
| 36 | Meta Muse Wonder / Wonder Full | Meta | n/a (not verified) | n/a | n/a | n/a | n/a | n/a | Chat | AA 44 / 50 (I) [AA][aa]; Arena Text 1,512 #4 (C) [Arena][arenatext] | n/a | n/a | Licence status unverified |
| 37 | Muse Spark 1.1 (as listed on MCP Atlas) | Meta | n/a | n/a | n/a | n/a | multimodal | n/a | Tool use, vision | MCP Atlas 88.10 #2 (I) [Scale][scale]; Arena Vision 1,294 (C) | n/a | n/a | Relation to open "Muse Spark Open" unverified |
| 38 | Magistral Medium | Mistral | Closed | Proprietary | n/a | n/a | text | n/a | Reasoning | n/a | n/a | API only | n/a [Mistral][mistral] |
| 39 | Devstral Medium | Mistral | Closed (enterprise) | Proprietary | n/a | n/a | text | n/a | Coding | n/a | n/a | API only | Enterprise only |
| 40 | Mistral OCR 4 | Mistral | Closed | Proprietary | n/a | n/a | doc→text | n/a | OCR | n/a | n/a | API only | n/a |
| 41 | Perplexity Sonar (Agent API) | Perplexity | Closed | Proprietary | n/a | n/a | text | search-grounded; routes to other vendors | Web research | n/a | conflicting across aggregators | API only | Sonar Chat Completions deprecated after 09-27 [Perplexity][pplx] |
| 42 | Atria Dawn Preview | n/a | n/a | n/a | n/a | n/a | n/a | n/a | Browsing | BrowseComp 92.5% #1 (Steel, 10-29) [Steel][steel] | n/a | n/a | Vendor unknown |
| 43 | **Kimi K3.1 Pro** (weights 11-04) | Moonshot | Open | n/a | n/a | 1M | n/a | n/a | Best open overall, agentic coding, browsing | AA 47, #1 open (I) [AA open][aaopen]; T-Bench 4.1 **59.7%** w/ Claude Code (10-24, S) [TB][tb]; BrowseComp 92.1% (Steel, 10-29) [Steel][steel]; MathArena 47.5% (I) [MA][ma] | n/a | No (API) | ~93 days behind Fable 5.1 [Raschka][rasch]; ~40 pts behind on MathArena |
| 44 | Kimi K3 (07-16) | Moonshot | Open | Custom Kimi K3 (attribution >100M MAU or $20M/mo) | 2.8T / 104B | 1M | n/a | n/a | Browsing | BrowseComp 91.2 (V); AA v4.3.2 43.6 (I) [geotoolbox][geo] | n/a | No | Too big to self-host |
| 45 | Kimi K2.7-Code (Jun) | Moonshot | Open | Modified MIT | ~1T / 32B | 256K | text | n/a | Coding | Earlier Kimi K2: SWE-bench Verified 65.8% / 71.6% w/ retries (V) [geotoolbox][geo] | n/a | No | K2 API closed to new sign-ups 10-31; retiring end of Dec |
| 46 | **Amazon Ergo** (12-01) | Amazon | Open | n/a | 1.1T / 55B | 1M | text only | n/a | Top US open model | AA 38 at $1.67/task (I) [AA][aa] | Bedrock $1/$3 [TechCrunch][ergo] | No | Text-only: no screenshots, charts, mockups |
| 47 | Tencent Hunyuan Hy4 | Tencent | Open | Preview Apache 2.0; final under Tencent Hy License | 770B / 49B (Preview) | 1M | n/a | n/a | General | AA 35 (I) [AA open][aaopen] | n/a | No | Licence tightened at final release |
| 48 | GLM-5.3 (08-14) | Z.ai | Open | Custom (Z.ai review for large MaaS) | 753B / 40B | 1M | text only | n/a | Long-horizon agentic, cyber | AA v4.3.2 44.8 → v5.0.1 32 (I); CyberGym 84.5 (V) [geotoolbox][geo] | n/a | No | No image input |
| 49 | GLM-5.2 | Z.ai | Open | MIT (per HN title) | n/a | n/a | text | n/a | Creative writing, long-horizon agents | SWE-bench Pro 62.1%, HLE 40.5 (V) [geotoolbox][geo]; "GPT-5.5 hallucinates 3x more" (one blog, 06-19) [HN][hn-glm] | n/a | No | n/a |
| 50 | DeepSeek V4-Pro (GA 08-13) | DeepSeek | Open | MIT | 1.6T / 49B | 1M | n/a | n/a | Cheap API coding | AA v5.0.1 23 (I) [geotoolbox][geo] | $1.74/$3.48 (2, conflicting) [dev.to][dsv4] | No | Price data inconsistent |
| 51 | DeepSeek V4-Flash (preview 04-24) | DeepSeek | Open | MIT | 284B / 13B | 1M | n/a | n/a | Math on a budget | IMO 2026 30/42, above gold cutoff (Cline, LLM-judged) [Cline][cline] | $0.14/$0.28 (2) [dev.to][dsv4] | No | Third-party grading only |
| 52 | DeepSeek V4.1-Flash-1017 (09-10, upd. 10-17) | DeepSeek | Open | MIT | 552B (+196B Engram) / 8B in, 16B out | 1M | text + vision | n/a | Cost pick for coding agents | AA v4.3.2 45.1 → v5.0.1 33 (I) [geotoolbox][geo] | off-peak $0.15/$0.60 (2) [agentpedia][agentpedia] | No (~510 GB) | "Flash" name misleading |
| 53 | DeepSeek V3.2 / V3.2-Speciale (2025-12-01) | DeepSeek | Open | MIT | n/a | n/a | text | n/a | Low refusal | UGI ~67.9, top open (early 2026) [Gigazine][gigazine] | n/a | No | Older |
| 54 | **Qwen4-35B-A3B** (12-04) | Alibaba | Open | Apache 2.0 | ~56.8B published / ~3B active | ~1M | text, image, video→text | reasoning effort off–xhigh | Small agentic coding, science | DeepSWE 61.8, T-Bench 4.1 21.2, GPQA 86.9, FrontierCode-AA 16.1 (V, 12-04); AA 25, #1 in 40–150B class (I) [i10x][i10x] | n/a | **No** at q4_K_M (~37 GB); 10.6–14.7 GB community quants unverified | Very verbose (175M output tokens vs 95.9M median); weak on hard coding [agentspulse][apulse] |
| 55 | Qwen3.8-27B (08-14) | Alibaba | Open | Apache 2.0 | 27B dense | n/a | n/a | n/a | Science, HF favourite | GPQA 89.2, DeepSWE 42.2 (V) [i10x][i10x]; ~22k likes, 4.95M downloads (12-01) [news-radar][nr1] | n/a | Likely spills (cf. qwen3.5:27b measured 6.3 tok/s) [hirokuze][hiro] | Slow on 16 GB |
| 56 | Qwen3.8-Max (2.4T-A95B, 08-12) | Alibaba | Open | Qwen3.8-Max License (not Apache) | 2.4T / 95B | 262K → 1.01M | multimodal | n/a | Vision | Arena Vision 1,295 #6 (C) [Vision][vision] | n/a | No | Custom licence |
| 57 | Qwen3.6-35B-A3B / 27B (Apr) | Alibaba | Open | Apache 2.0 | 35B/3B; 27B | n/a | n/a | n/a | Local coding default (24 GB) | Most-cited local daily driver (HN, 06-15) [HN][hn-local] | n/a | Likely spills (inference) | Needs 24 GB to be comfortable |
| 58 | Qwen3.5 family (Feb–Mar) | Alibaba | Open | Apache 2.0 | 397B-A17B … 0.8B | 262K+ | text, image, video, docs | n/a | Small multimodal | 9B: 57.8 tok/s, 25/34 (Linux ROCm) [hirokuze][hiro]; 9B: 81.7 ROCm / 92.3 Vulkan tok/s (Windows llama.cpp) [localaimaster][lam] | n/a | 9B **fits (measured)**; 27B spills, 6.3 tok/s | 9B gave empty replies, 3/10 MMLU in one suite; `qwen35` arch rejected by older Ollama |
| 59 | Qwen3-14B | Alibaba | Open | n/a | 14B | n/a | text | n/a | Local general/tools | 52.2 tok/s, **33/34** (Linux ROCm) [hirokuze][hiro] | n/a | **Fits (measured)** | Older generation |
| 60 | Qwen3-Coder-30B-A3B | Alibaba | Open | n/a | 30B / 3B | n/a | text | n/a | Local coding | Q4_K_M (~18 GB) spills: 30.6 tok/s ROCm / 22.6 Vulkan; PP 274 / 529 (Windows llama.cpp) [localaimaster][lam] | n/a | **Spills but usable (measured)** | Prompt processing slow when spilled |
| 61 | MiniMax M3 (Jun) | MiniMax | Open | MiniMax Community (non-commercial base grant) | 428B / 23B | 1M | image + video in | n/a | Multimodal reasoning | n/a | n/a | No | Restrictive licence |
| 62 | MiniMax-M4 | MiniMax | Open | n/a | n/a | n/a | n/a | n/a | General | AA 47 (Max) (I) [AA][aa] | n/a | No | Specs not found |
| 63 | Xiaomi MiMo-V2.6-Pro (09-21) | Xiaomi | Open | MIT | 1.02T / 42B | 1M | text, image, video, audio | n/a | Omni-modal | AA v4.3.2 46.3 → v5.0.1 30 (I); HLE 49.4% [geotoolbox][geo] | n/a | No | Tooling and quants lag |
| 64 | StepFun Step 5 Preview (~09-20) | StepFun | Open | StepFun Model License 1.0 | 600B / 27B | up to 1M | n/a | n/a | General | AA v4.3.2 43.7 → 29 (I) [geotoolbox][geo] | n/a | No | Custom licence |
| 65 | Meta Muse Spark Open (10-15) | Meta | Open | Muse Model License (limited commercial) | 816B / 42B | 1M | natively multimodal | n/a | Multimodal | n/a | n/a | No | Licence limits |
| 66 | Meta Muse Glimmer (08-10) | Meta | Open | Apache 2.0 | ~30B dense | 128K | n/a | n/a | Tool use (claimed) | Claims to beat Gemma 4 / Qwen3.6-27B on MCP Atlas (V, no figures) [geotoolbox][geo] | n/a | Likely spills (30B dense, unmeasured) | Unsubstantiated claims |
| 67 | Llama 4 Scout / Maverick (2025-04) | Meta | Open | Llama 4 Community (700M MAU; EU multimodal withheld) | 109B/17B; 400B/17B | "10M" (marketing ceiling) | multimodal | n/a | Legacy | n/a | n/a | No | No 2026 Llama release [Konishi][kon] |
| 68 | Llama 3.1 8B Instruct | Meta | Open | Llama community | 8B | n/a | text | n/a | Fine-tune base | 3.54M downloads, still trending (12-11) [HF][hf] | n/a | Likely fits | Old |
| 69 | Mistral Large 4 (GA 10-29) | Mistral | Open | Mistral Ecosystem Open-Weight (hosted services need commercial licence) | 1.05T / 52B + 1.6B vision | 1M | text + vision | n/a | Multimodal | n/a | n/a | No | Hosting restriction |
| 70 | Mistral Medium 3.5 | Mistral | Open | Modified MIT | 128B dense | 256K | n/a | n/a | Merged instruct/reasoning/coding | n/a | n/a | No | Release date conflicts |
| 71 | Mistral Small 4 (03-16) | Mistral | Open | Apache 2.0 | MoE, counts n/a | 256K | multimodal | configurable reasoning | Folds Magistral, Pixtral and Devstral into one | n/a | n/a | n/a | n/a |
| 72 | Devstral Small 2 | Mistral | Open | Apache 2.0 | 24B | n/a | text | n/a | Coding | n/a | n/a | Unmeasured | Hosted Devstral 2 retired 07-31 |
| 73 | Mistral Large 3 / Ministral 3 (2025-12-02) | Mistral | Open | Apache 2.0 | 675B/41B; 3B/8B/14B | 256K | n/a | n/a | Small local | n/a | n/a | Ministral likely fits | Older |
| 74 | **Gemma 4 12B** (Jun) | Google | Open | Apache 2.0 | 12B | 256K | text, image, audio | tools (Ollama tag on derivatives) | Local vision, 16 GB general | 54.5 ROCm / **64.6 Vulkan** tok/s (Windows llama.cpp) [localaimaster][lam]; community 16 GB and vision pick [synthesis][bigguy] | n/a | **Fits (measured)** | Abliterated variants vary widely (rows 92, 101) |
| 75 | Gemma 4 26B-A4B / 31B | Google | Open | Apache 2.0 | 26B/4B; 31B | 256K | 31B drops audio | n/a | Local mid-size | n/a | n/a | Likely spills (synthesis puts 26B Q4 in 8–12 GB tier; inconsistent) | n/a |
| 76 | Gemma 4 E2B / E4B | Google | Open | Apache 2.0 | small | 128K | text, image, audio | n/a | Tiny/edge | Community <8 GB pick [synthesis][bigguy] | n/a | Fits | Low capability |
| 77 | gpt-oss-120b (2025-08) | OpenAI | Open | Apache 2.0 | 117B / 5.1B | 128K | text | n/a | Multilingual (single HN report) | n/a | n/a | No (heavy offload) | Weak broad knowledge, small context [geotoolbox][geo] |
| 78 | **gpt-oss-20b** (2025-08) | OpenAI | Open | Apache 2.0 | 21B / 3.6B | 128K | text | tool use (suite 33/34) | **Fastest good local model** | **91.9 tok/s, 33/34** (Ollama 0.18.2, Linux ROCm, same CPU) [hirokuze][hiro] | n/a | **Fits (measured)** | Text only; 128K context |
| 79 | NVIDIA Nemotron 3.5 Super VL (10-15) | NVIDIA | Open | n/a | 120B / 12B | 1M | vision-language | n/a | Vision | n/a | n/a | No | n/a [startrise][startrise] |
| 80 | Nemotron 3.5 Lightning (08-11) | NVIDIA | Open | n/a | 30B / 3B | n/a | n/a | n/a | Small MoE | n/a | n/a | Likely spills like 30B-A3B | n/a |
| 81 | Nemotron 3.5 Bolt E2B-2GB / E4B-4GB | NVIDIA | Open | n/a | E2B / E4B | n/a | n/a | n/a | Tiny | n/a [HF][hf] | n/a | Fits | Sources conflict on what "Bolt" is |
| 82 | Nemotron Cascade 2 | NVIDIA | Open | n/a | 30B / 3B | n/a | n/a | n/a | 16 GB pick | Community 16 GB pick [synthesis][bigguy] | n/a | Fits with offload (unmeasured) | n/a |
| 83 | IBM Granite 4.1 / 4.2 / Switch 4.1; Vision 5.0 4B (11-30) | IBM | Open | Apache 2.0 (Switch 4.1) | Vision 4B | n/a | Vision 5.0 | n/a | Docs/vision | n/a [startrise][startrise] | n/a | Likely fits | n/a |
| 84 | Phi-4-reasoning-vision (03-04) | Microsoft | Open | MIT | 15B | n/a | multimodal, selective CoT | n/a | Local vision reasoning | n/a [Konishi][kon] | n/a | Likely fits | n/a |
| 85 | MiniCPM5-15B-A2.5B (~12-03) | OpenBMB | Open | n/a | 15B / 2.5B | n/a | text | n/a | Small MoE | GGUF ~199k downloads [HF][hf] | n/a | Likely fits | Unmeasured |
| 86 | Cohere Command A+ (May) | Cohere | Open | Apache 2.0 | 218B / ~25B | n/a | n/a | n/a | Enterprise RAG | n/a [nhimg][nhimg] | n/a | No | n/a |
| 87 | GLM-4.7 Flash | Z.ai | Open | n/a | n/a | n/a | text | tools/thinking (Ollama tags on derivative) | Local agentic coding | "Best at coding agentically" (one HN user, 06-15) [HN][hn-local] | n/a | n/a | Single anecdote |
| 88 | Nous Hermes 4 70B / 405B; Hermes 4.3-36B | Nous Research | Open | Llama licence (70B/405B) | 70B, 405B; 36B (Seed-OSS base) | n/a | text | n/a | Low-restriction reasoning | n/a [Hermes 4][hermes4] | n/a | No (36B likely spills) | Uncensored by fine-tune |
| 89 | Dolphin X1 Trinity Nano | dphn (Cognitive Computations) | Open | n/a | small | n/a | text | n/a | Uncensored chat | n/a [HF][dolphin] | n/a | Likely fits | No 2026 flagship |
| 90 | LiquidAI LFM3-1.7B | Liquid AI | Open | n/a | 1.7B | n/a | text | n/a | Factual abstention | AA-Omniscience hallucination 8%, 3rd lowest (I) [AA-O][aaom] | n/a | Fits | Tiny model |
| 91 | HF trending small/novel: Nanbeige4.3-3B, LFM2.5-24B-A2B, ERNIE-5.5-Flash-Preview, ZAYA1.5-8B-Diffusion, Ternary-Bonsai-2.5-27B GGUF | various | Open | n/a | as named | n/a | text | n/a | Experimentation | Bonsai GGUF 1.41M downloads [HF][hf] | n/a | Mostly fit | Trending reflects novelty, not quality |
| 92 | huihui_ai **gemma-4-abliterated** | huihui-ai | Open (abliterated) | Gemma terms carry over | Gemma 4 sizes | 256K | vision, audio | tools/thinking tags | Low-refusal local | 1.5M pulls [Ollama][ollhh]; 12B: KL 0.843, MMLU-Pro −5.6, IFEval −5.4, TruthfulQA −14.3pp, GPQA −8.1pp, **24% empty/loop**, 89.8% compliance (DreamFast, Aug, I) [DreamFast][df12] | n/a | 12B fits | Largest capability/truthfulness loss among tested 12B variants |
| 93 | huihui_ai **Qwen3.8-abliterated** (27B) | huihui-ai | Open (abliterated) | Apache 2.0 | 27B | n/a | vision | tools/thinking | Low-refusal, knowledge preserved | 535.8K pulls; KL 0.0535, MMLU-Pro 62.67 vs 62.82 base, GSM8K 91.7, **44% unterminated thinking at temp 0** (DreamFast 08-26–09-10, I) [DreamFast][df27] | n/a | Likely spills | Thinking loops; TQA −3.3pp |
| 94 | huihui_ai Qwen3.6-abliterated | huihui-ai | Open (abliterated) | Apache 2.0 | 27B / 35B | n/a | vision | tools/thinking | Low-refusal | 434.4K pulls; no independent eval [Ollama][ollhh] | n/a | Likely spills | Unevaluated |
| 95 | huihui_ai qwen3.5-abliterated | huihui-ai | Open (abliterated) | Apache 2.0 | Qwen3.5 sizes | n/a | n/a | n/a | Low-refusal | 824.2K pulls [Ollama][ollhh] | n/a | 9B fits | Unevaluated |
| 96 | huihui_ai deepseek-r1-abliterated | huihui-ai | Open (abliterated) | MIT base | incl. 8B | n/a | text | **thinking only, no tools tag** | Low-refusal reasoning | 784K pulls [Ollama][ollhh] | n/a | 8B fits | **Exclude from tool routes**; ~1 year old |
| 97 | huihui_ai glm-4.7-flash-abliterated | huihui-ai | Open (abliterated) | n/a | n/a | n/a | text | tools/thinking | Low-refusal coding | 341.5K pulls [Ollama][ollhh] | n/a | n/a | Unevaluated; ~10 months old |
| 98 | huihui_ai gpt-oss-abliterated | huihui-ai | Open (abliterated) | Apache 2.0 base | 20B / 120B | 128K | text | n/a | Low-refusal | 458.9K pulls [Ollama][ollhh] | n/a | 20B likely fits | Unevaluated |
| 99 | huihui_ai Qwen4-abliterated | huihui-ai | Open (abliterated) | Apache 2.0 base | 35B-A3B | ~1M | multimodal | n/a | Newest base | 3.8K pulls, hours old (12-11) [Ollama][ollhh] | n/a | No at q4 | Unevaluated |
| 100 | Qwen4-35B-A3B uncensored GGUFs (OS-Software Heretic-v2, orcarouter, SC117, alesha-pro) | community | Open (abliterated) | Apache 2.0 base | 35B-A3B | ~1M | multimodal | n/a | HF trending | 489k / 349k / 254k / 197k downloads [HF][hf] | n/a | Only small quants | Unevaluated |
| 101 | TrevorJS Gemma 4 12B (Heretic) | TrevorJS | Open (abliterated) | Gemma terms | 12B | 256K | as Gemma 4 | n/a | Best-preserved 12B | KL 0.087, MMLU-Pro −2.0, IFEval +0.9 (I) [DreamFast][df12] | n/a | Fits | No Ollama tag noted |
| 102 | orcarouter / heterodoxin "apostate" Qwen3.8-27B | community | Open (abliterated) | Apache 2.0 | 27B | n/a | n/a | n/a | Best overall / near-base safe pick | DreamFast picks (I) [DreamFast][df27] | n/a | Likely spills | Most low-KL variants loop 26–45% |
| 103 | mlabonne NeuralDaredevil-8B-abliterated; Llama 3.1 8B abliterated (mannix, mlabonne) | mlabonne et al. | Open (abliterated) | Llama licence | 8B | n/a | text | n/a | Classic small uncensored | DPO "healing" recovered most losses except GSM8K (2024) [mlabonne][mlab] | n/a | Fits | Old base |
| 104 | huihui_ai llama3.3-abliterated | huihui-ai | Open (abliterated) | Llama licence | 70B | n/a | text | n/a | Large uncensored | 64.7K pulls [Ollama][ollhh] | n/a | No | Unevaluated |

### Part B — image and video generators

Generation models are scored on arena Elo rather than on task benchmarks. On the AA boards, gaps under about 15 Elo are noise. AA and Arena use different Elo scales, so compare each column only within itself.

| # | Model (release) | Vendor | Open? | Type | Score (date, provenance) | Price | Fit on 16 GB | Notes / weaknesses |
|---|---|---|---|---|---|---|---|---|
| B1 | **GPT Image 2.6** Sunburst / Flare (Nov) | OpenAI | Closed | Image gen + edit | AA T2I **1266 #1** / 1228 (read 12-11) [AA T2I][t2i]; Arena T2I 1,415 / 1,375 (12-08, C) [Arena][arenaimg] | $210.72/1k at "max" (AA); ~$0.025–0.053/image by token pricing (2) [aipricing][aipricing] | API only | Most expensive; 2.6 can burn 3.3–4.2x more output tokens than 2.5 |
| B2 | **GPT Image 2.5** Sunburst / Flare (Sep) | OpenAI | Closed | Image gen + edit | AA 1227 / 1213; **Arena T2I 1,429 #1** (12-08, C); Arena edit 1,519 #1 (11-29, 2) [whatisthelatest][witl] | $210.72/1k | API only | Same cost profile |
| B3 | GPT Image 2 (Apr) | OpenAI | Closed | Image gen | AA 1198; Arena 1,381 | $211/1k | API only | Superseded |
| B4 | **Nano Banana 3** (12-08) | Google | Closed | Image gen, layer edit, layered SVG | AA 1212 #5; Arena 1,356 | **$33.60/1k** (AA); ~$0.034 at 1K, $0.34 at 8K (2) [9to5Google][nb3] | API only | SynthID + C2PA on every image; no free API tier |
| B5 | Nano Banana 2.1 / Pro | Google | Closed | Image gen | AA 1171 / 1117 | $33.60 / $134 per 1k | API only | Superseded |
| B6 | MAI-Image-2.7 / -Flash (Nov) | Microsoft | Closed | Image gen | AA 1206 / 1161; Arena 1,377 | $34.82 / $10.24 per 1k | API only | n/a |
| B7 | FLUX 3.1 Fast / Quality (Dec) | Black Forest Labs | Closed API | Image gen | AA 1186 / 1183 | **$15** / $30 per 1k | API only | Best cheap tier |
| B8 | FLUX 3 Image (Oct) | Black Forest Labs | Closed API | Image gen | AA 1116 | $48/1k | API only | Superseded by 3.1 |
| B9 | Kling Image 4.0 (Nov) | Kuaishou | Closed | Image gen | AA 1177 | $63/1k | API only | n/a |
| B10 | Grok Imagine Image 2.0 (Aug) | xAI | Closed | Image gen | AA 1167; Arena 1,317 | $60/1k | API only | n/a |
| B11 | Canva Craft (Oct) | Canva | Closed | Design-oriented image gen | AA 1154 (#15) | $30/1k | API only | AA's UI/UX category leader not extractable |
| B12 | Seedream 5.5 (Nov) | ByteDance | Closed | Image gen | AA 1133; Arena 1,296 | $20/1k | API only | n/a |
| B13 | Meta Muse Image (Jul) | Meta | Closed | Image gen | AA 1126; Arena 1,265 | $10/1k | API only | n/a |
| B14 | Reve 2.1 | Reve | Closed | Image gen | Arena 1,302 | n/a | API only | n/a |
| B15 | **Recraft V4.1** | Recraft | Closed | Raster + **native SVG** | First-try text accuracy ~85–90% (2, unverified) [review][rvi] | $0.035 raster, $0.08 SVG, $0.30 Pro SVG [Recraft][recraft] | API only | Only native-SVG generator found |
| B16 | Ideogram 4.x | Ideogram | Closed API (4.0 shows HF badge, unverified) | Text-in-image | AA 1024 (4.0 Quality) [AA open][t2iopen] | 4.6: ~$0.03–0.10/image (2) [apiscout][apiscout] | API only | Raster only |
| B17 | Midjourney V8.x | Midjourney | Closed | Image (+10 s video in V8.1) | Absent from both arena top lists | Official API in limited rollout (May) (2) [wavespeed][wavespeed] | n/a | Not routable without a GA API |
| B18 | Ming-Image-0.2-Design (Nov) | InclusionAI | Open | Design image gen | **AA 1094, top open** [AA open][t2iopen] | self-host | Unknown (params not fetched) | n/a |
| B19 | H3-Image | MiniMax | Open (HF badge) | Image gen | AA 1065 | self-host | Unknown | Licence unverified |
| B20 | **Qwen-Image-2.1** (Sep) | Alibaba | Open | Image gen | AA 1046; Arena "best open model", 86% of frontier [Arena][arenaimg] | self-host | Likely fits as fp8 / GGUF Q4–Q6 (unmeasured) | Licence not fetched |
| B21 | FLUX 3 Klein (Oct); FLUX.2 [klein] 9B / 4B (Jan) | Black Forest Labs | Open | Image gen | AA 1038; 930 / 836 | self-host | Fits | Lower quality |
| B22 | Z-Image Turbo (2025-12) | n/a | Open | Fast image gen | AA 935 | self-host | Likely fits | n/a |
| B23 | FLUX.1 [dev] (2024) | Black Forest Labs | Open | Image gen | AA 809; **34.4 s fp8 at 1024², 40 steps, on a 9070 XT** [ROCm #4846][rocm4846] | self-host | **Fits (measured)** | Old |
| B24 | **Agnes Video 3.0 Preview** (Dec) | Sapiens AI | Closed | Video + audio | **AA T2V with-audio 1176 #1** [AA T2V][t2v] | $4.80/min | API only | Preview |
| B25 | Utopai X (Sep) | Utopai Studios | Closed | Video + audio | 1173; silent board 1144 #1 | **no API** | n/a | Not routable |
| B26 | Wan 3.0 (Aug) | Alibaba | Closed (API-only) | Video + audio | 1171 | $12/min | API only | Wan 2.6+ has no open weights [insiderllm][insider] |
| B27 | MiniMax H3 (Jul) | MiniMax | Open (HF badge) | Video + audio | 1162 | $4.80/min | **No**: int8 42.5 GB | Licence excludes US, EU, UK and South Korea [insiderllm][insider] |
| B28 | Hyperflow H3 (Sep) | Video Rebirth | Open (HF badge) | Video | 1156; silent board top open 1137 | API "coming soon" | Unknown | n/a |
| B29 | Seedance 2.5 (Jul) | ByteDance | Closed | Video + audio | 1150 | $34.12/min; Flash 720p $9 | API only | Most expensive |
| B30 | MAGI-2 (Nov) | Sand.ai | Closed | Video + audio | 1150 | $4.80/min | API only | n/a |
| B31 | FLUX 3 Max video (Oct) | BFL via fal | Closed | Video | 1150 | $8.70/min | API only | n/a |
| B32 | Gemini Omni Flash 1.2 (Nov) | Google | Closed | Video + audio | 1149 | $6.26/min | API only | Google's preferred video line |
| B33 | HeyGen Video 1 (Oct) | HeyGen | Closed | Video | 1148 | **$2.40/min** | API only | n/a |
| B34 | Kling 4.0 (Oct) | Kuaishou | Closed | Video | 1144 | $12.60/min | API only | n/a |
| B35 | Grok Imagine Video 1.5 (May) | xAI | Closed | Video | 1050 (#21) | $15/min | API only | Low rank for price |
| B36 | Veo 3.1 (Lite/Fast/Quality) | Google | Closed | Video | Not in AA with-audio top 25 | ~$0.05–0.60/s (2, conflicting) [cloudzero][cloudzero] | API only (Vertex) | Being displaced by Omni Flash |
| B37 | Sora | OpenAI | Discontinued | Video | n/a | API shut 09-24 [digitalapplied][dapplied] | n/a | Gone |
| B38 | **Wan 2.2** (TI2V-5B, A14B) | Alibaba | Open | Video | n/a | self-host | **Fits as GGUF**: 5B Q4 3.4 GB; A14B Q4 9.7 GB/expert, Q5 reportedly fits [insiderllm][insider] | No AMD timings found; ~5 s clips |
| B39 | LTX-2.5 | Lightricks | Open (free under $10M revenue) | Video + **synced audio** | AA LTX-2.x 828–935 | self-host | Borderline: distilled Q4 12.2 GB plus Gemma 4 12B encoder offload; vendor minimum 32 GB | Only open model with audio; low arena rank |
| B40 | HunyuanVideo 1.5 | Tencent | Open | Video | n/a | self-host | Borderline: 14 GB with offload (publisher) vs 24 GB (ComfyUI) | No audio; licence excludes EU, UK and South Korea |

## Eight category winners, ranked by strength of evidence

Each table below ranks picks by how strong the evidence is, not only by headline score. Independent, harness-run, recent evidence ranks above vendor claims, and ties within a board's confidence interval are shown as ties. "On this PC" means Ollama or ComfyUI on the Ryzen 7 9800X3D + RX 9070 XT 16 GB + 32 GB RAM. Its honest answer is often "route to the cloud".

### Browsing and agentic research: Opus 5.5 holds the only fresh independent board

Browsing has the thinnest current evidence of any category. No December BrowseComp, GAIA or WebArena board was found, and the official OSWorld 2.0 board has been frozen since 25 Jun ([Epoch OSWorld][osw]). The freshest independent signal is Vals. Every top configuration on its **Web Search Index (17 Nov) pairs a search tool with Claude Opus 5.5**, and Opus 5.5 also tops **CUA-bench Work (2 Dec)**, ahead of Gemini 4 Carbon and Neon ([Vals][vals]). On Scale's Remote Labor Index, Fable 5.2 leads at 41.25, almost twice Neon's 23.33 ([Scale][scale]). Grok 4.7 deserves a specialist slot despite its weaker index scores, because it is the only flagship with server-side **X Search** for real-time social data ([xAI][xai]).

| Rank | Closed (API) | Open-weight | On this PC |
|---|---|---|---|
| 1 | Claude Opus 5.5: Vals Web Search Index top configs (11-17, I); CUA-bench Work #1 (12-02, I) | Kimi K3.1 Pro: BrowseComp 92.1% (Steel, 10-29) | No local model has a browsing benchmark; route out |
| 2 | Claude Fable 5.2: RLI 41.25 #1 (I); Arena Agent 1,433 #1; OSWorld 2.1 89.3% (V) | Kimi K3: BrowseComp 91.2 (V) | gpt-oss-20b for read-only summarising of pages fetched by a cloud agent (92 tok/s) |
| 3 | Gemini 4 Carbon / Neon: CUA-bench Work #2/#3; Arena Agent ~1,310 at **$2.26–2.69/task** (vs Fable $12.06) | DeepSeek V4.1-Flash: cost pick (2) | Gemma 4 12B where screenshots need reading |
| 4 | GPT-6.2 Astra: Agents' Last Exam 77.6% (V); AA AutomationBench 77.2% (I) | — | — |
| Specialist | Grok 4.7 (X Search); Perplexity Sonar Agent API; Gemini Deep Research (preview) | — | — |

### Coding: Claude leads, but four labs sit within the noise

Coding has the deepest evidence, and it points to Claude. Fable 5.2 leads Scale's **SWE Atlas (80.55±4.80)**, Vals's independent Terminal-Bench 4.1 re-run, ProgramBench and Vibe Code Bench ([Scale][scale], [Vals][vals]). On the public Terminal-Bench 4.1 board, however, Opus 5.5 and Fable 5.2 tie at 65.8%, Carbon via Antigravity scores 64.5%, Sonnet 5.5 63.9%, Astra via Codex 62.1% and Sol 61.5%. Most of those gaps sit within the ±3-point intervals ([Terminal-Bench][tb]). Gemini 4 Neon tops AA's Coding Agent Index at 58.6, but its own launch data shows the lead depends on harness ([savvymonk][savvy], [DataCamp][dc]). Within a confidence interval, the harness and $/task matter more than the vendor. Sol delivers about 94% of Opus's Terminal-Bench score at half the list price.

| Rank | Closed (API) | Open-weight | On this PC |
|---|---|---|---|
| 1 | Claude Fable 5.2: SWE Atlas 80.55 (I); Vals T-Bench 4.1 #1 (12-10, I); T-Bench 65.8% (S) | Kimi K3.1 Pro: T-Bench 4.1 59.7% w/ Claude Code (10-24, S) | Qwen3-Coder-30B-A3B: spills but 23–31 tok/s (measured) |
| 2 | Claude Opus 5.5: T-Bench 65.8% (S); SWE-bench Multimodal #1 (12-02, I) | GLM-5.2/5.3: long-horizon agentic; SWE-bench Pro 62.1% (V) | gpt-oss-20b: 92 tok/s, 33/34 suite (measured) |
| 3 | Gemini 4 Carbon (64.5%, S) / Neon (AA Coding Agent Index 58.6 #1, I) | DeepSeek V4-Pro / V4.1-Flash: cheapest near-frontier API (2) | Qwen3-14B: 52 tok/s, 33/34 (measured) |
| 4 | GPT-6.2 Astra (62.1%, S; Vals #2) and **Sol (61.5% at $2/$10)** | Qwen4-35B-A3B: DeepSWE 61.8 (V) but FrontierCode-AA 16.1 | Qwen4-35B-A3B only via unverified 10–15 GB community quants |
| 5 | Claude Sonnet 5.5: 63.9% (S); Code Migration #1 (I) | — | — |

### Media and vision understanding: Gemini is the only flagship that sees video

Gemini 4 is the only big-three flagship family with **native audio and video input**. Claude takes text and image only ([Gemini models][gm], [Claude models][cm]). Neon leads Scale's perception benchmark, **Humanity's Sixth Sense, at 75.86**, ahead of Carbon (71.10) and Hydrogen (63.35) ([Scale][scale]). Its vendor-reported LVBench video score of 89.0% beats Sol (87.6%) and Opus 5.5 (83.7%). Sol, however, wins Google's own Chartography chart-reading test, 75.1% to 73.5% ([DataCamp][dc]). Crowd votes on Arena Vision still favour Claude Fable 5 (1,309) and Fable 5.2 (1,302). That board is stale: it has no Gemini 4 entries and is bunched within 16 points ([Arena Vision][vision]).

| Rank | Closed (API) | Open-weight | On this PC |
|---|---|---|---|
| 1 | Gemini 4 Neon: Humanity's Sixth Sense 75.86 (I); LVBench 89.0% (V); audio + video input | Qwen3.8-Max: Arena Vision 1,295 (C) | Gemma 4 12B: image + audio, community vision pick, 55–65 tok/s |
| 2 | GPT-6.2 Astra: AA MMMU-Pro 89.5% (I); Sol wins Chartography 75.1% (V) | MiMo-V2.6-Pro: text/image/video/audio | Phi-4-reasoning-vision 15B (MIT; unmeasured) |
| 3 | Gemini 4 Carbon: 71.10 (I) | MiniMax M3; Mistral Large 4; Nemotron 3.5 Super VL | Qwen3.5-9B (multimodal; 58–92 tok/s, but flaky replies) |
| 4 | Claude Fable 5 / 5.2: Arena Vision 1,309 / 1,302 (C, stale) | DeepSeek V4.1-Flash (native vision) | Granite Vision 5.0 4B for documents (unmeasured) |

### Image generation: OpenAI leads, Google wins on price

OpenAI holds the top of both image arenas: **GPT Image 2.6 Sunburst at 1266 on AA** and **GPT Image 2.5 Sunburst at 1,429 on Arena** ([AA T2I][t2i], [Arena][arenaimg]). At the "max" quality setting, however, it costs $210.72 per 1,000 images. **Nano Banana 3 sits 54 Elo lower at one-sixth of the price** ($33.60/1k) and adds layer editing, transparent backgrounds and layered SVG output. Every Nano Banana 3 image carries a SynthID watermark and C2PA credentials ([9to5Google][nb3]). For logos, Recraft V4.1 is the only native-SVG generator found, at $0.08 per vector image ([Recraft][recraft]). No open-weights model reaches AA's top 25. The best, Ming-Image-0.2-Design, scores 1094 ([AA open][t2iopen]).

| Rank | Closed (API) | Open-weight | On this PC |
|---|---|---|---|
| 1 | GPT Image 2.6 / 2.5 Sunburst: AA 1266, Arena 1,429 (premium) | Ming-Image-0.2-Design: AA 1094 | FLUX.2 klein 4B/9B or FLUX 3 Klein (fits) |
| 2 | Nano Banana 3: AA 1212 at $33.60/1k (default) | H3-Image (MiniMax): 1065 | Qwen-Image-2.1 fp8/GGUF (Arena "best open"; unmeasured on AMD) |
| 3 | MAI-Image-2.7: 1206 at $34.82/1k | Qwen-Image-2.1: 1046 | Z-Image Turbo; SDXL |
| 4 | FLUX 3.1 Fast: 1186 at **$15/1k** (cheap tier) | FLUX 3 Klein: 1038 | FLUX.1-dev fp8: 34.4 s per 1024² image (measured on 9070 XT) |
| Specialist | Recraft V4.1 (SVG/logos); Ideogram (raster text, 2) | — | — |

### Video generation: twelve models within 30 Elo, so choose on price

Video has no meaningful leader. On AA's with-audio text-to-video board, ranks 1–12 span 1144–1176 Elo. Agnes Video 3.0 Preview (1176, $4.80/min), Utopai X (1173, no API) and Wan 3.0 (1171, $12/min) are statistically indistinguishable from MiniMax H3 (1162, $4.80/min) or HeyGen Video 1 (1148, $2.40/min) ([AA T2V][t2v]). Snapshot leaders also swap between index versions. A 2 Sep scrape had Gemini Omni Flash first at 1238, on an Elo scale that has since been re-based ([benchmarklist][bmlist]). OpenAI exited the category: the **Sora API shut down on 24 Sep** ([digitalapplied][dapplied]).

| Rank | Closed (API) | Open-weight | On this PC |
|---|---|---|---|
| 1 (tie) | Agnes Video 3.0 Preview: 1176, $4.80/min | Hyperflow H3: silent board top open 1137 (API soon) | Wan 2.2 TI2V-5B Q4 (3.4 GB), comfortable |
| 1 (tie) | Wan 3.0: 1171, $12/min | MiniMax H3: 1162, but 42.5 GB int8 and licence excludes US/EU/UK/KR | Wan 2.2 A14B Q4/Q5 GGUF + lightning LoRA (minutes per 5 s clip, no AMD timings) |
| 1 (tie) | MiniMax H3 / MAGI-2: $4.80/min | LTX-2.5: only open model with audio | LTX-2.5 distilled Q4 (12.2 GB) with encoder offload, borderline |
| 4 | Gemini Omni Flash 1.2: 1149, $6.26/min | HunyuanVideo 1.5: no audio, licence geo-limits | — |
| Budget | HeyGen Video 1: $2.40/min; Pika H3 Flex: $2.10/min | — | — |

### Design and UI: Claude owns WebDev Arena by 43 Elo

UI generation is Claude's clearest lead. **Opus 5.5 scores 1,817 and Fable 5.2 1,815 on Arena WebDev** (10 Dec, 1.1M votes), 43 Elo clear of GPT-6.2 Astra and Sonnet 5.5 at 1,772. That gap is large next to the board's ~15-Elo noise floor ([WebDev][webdev]). Vals's Vibe Code Bench 1-100 puts Astra first, ahead of Carbon and Neon ([Vals][vals]). OpenAI reports Astra leading 3D generation (AA-3D Elo 1,318 vs Fable 5.2 1,271, vendor-reported) ([OpenAI][oai62]). No open-weight model appears in the WebDev top 10, and no local model has a UI benchmark. For design *images*, use Nano Banana 3 (layered, editable SVG), Recraft (vector) or Canva Craft ([9to5Google][nb3], [AA T2I][t2i]).

| Rank | Closed (API) | Open-weight | On this PC |
|---|---|---|---|
| 1 | Claude Opus 5.5: WebDev 1,817 (12-10, C) | n/a (none in WebDev top 10) | None benchmarked; route out |
| 2 | Claude Fable 5.2: 1,815 (C); Vibe Code Bench v1.1.1 #1 (12-08, I) | Ming-Image-0.2-Design (design images) | Qwen-Image-2.1 / FLUX for mock-up images |
| 3 | GPT-6.2 Astra: 1,772 (C); Vibe Code Bench 1-100 #1 (12-03, I); AA-3D 1,318 (V) | — | — |
| 4 | Sonnet 5.5: 1,772 (C), at half Opus's price | — | — |

### Math: GPT-6.2 Astra is the clearest single leader in any category

Math is the one category where a single model leads on several independent boards at once. **GPT-6.2 Astra leads MathArena at 86.1%±4.2** ([MathArena][ma]). It also tops ARC-AGI-2 at 95.8% (at $29.5K of compute) ([ARC Prize][arc]) and reaches FrontierMath Tier 4 at 100% per Epoch via BenchLM ([BenchLM][bla]). Fable 5.2 is the exception on the hardest abstract-reasoning set, leading **ARC-AGI-3 at 81.2%** to Astra's 70.3%. A Kaggle entry from Tufa Labs reached 72.6% for just $12.11, which shows how much frontier scores reflect bought compute ([ARC Prize][arc]). The best open model, Kimi K3.1 Pro, scores 47.5% on MathArena, about 40 points behind ([MathArena][ma]). One 2026 IMO result is still worth noting: DeepSeek V4 Flash scored 30/42, above the gold cutoff, in Cline's LLM-judged run. That grading is unofficial ([Cline][cline]).

| Rank | Closed (API) | Open-weight | On this PC |
|---|---|---|---|
| 1 | GPT-6.2 Astra: MathArena 86.1% (I); ARC-AGI-2 95.8%; FrontierMath T4 100% | Kimi K3.1 Pro: MathArena 47.5% (I) | gpt-oss-20b (33/34 general suite; no math board) |
| 2 | Gemini 4 Neon: MathArena 84.6%±7.8 (I) | DeepSeek V4-Flash: IMO 2026 30/42 (LLM-judged) | Qwen3-14B (33/34 suite) |
| 3 | GPT-6.2 Sol: 83.4% at **$1.56/run** (value pick) | Qwen3.8-27B: GPQA 89.2 (V) | Avoid abliterated variants for math: GSM8K is the most damaged metric |
| 4 | Claude Fable 5.2: ARC-AGI-3 81.2% #1; HLE-Diamond 72.4 #1 (I) | — | — |

### Function calling and tool use: the data is old, so local testing decides

Tool-use evidence is the weakest of any category that matters to AgentDeck. **BFCL V4 was last updated on 12 Apr 2026**, and no tau-bench figures were found for any December flagship. Anthropic explicitly did not report tau-bench for Opus 5.5 ([BFCL][bfcl], [morphllm][morph]). The one fresh board is Scale's **MCP Atlas**: Gemini 4 Argon 90.70, Muse Spark 1.1 88.10, Claude Fable 5.1 87.20 ([Scale][scale]). Argon is unselectable after 15 Dec, so its slot passes to Carbon. There is also an integration fact: **Fable 5.2 returns HTTP 400 on forced `tool_choice`** (`any` or a named tool) and rejects temperature/top_p. Any AgentDeck route that forces a tool call must use Opus 5.5, Sonnet 5.5 or another vendor ([TecAdmin][tec]). On the local side, one HN user called recent Qwen the first time "local tool calling works consistently". Tool-calling reliability is still the top complaint among people running models locally ([HN][hn-local]).

| Rank | Closed (API) | Open-weight | On this PC |
|---|---|---|---|
| 1 | Gemini 4 Argon → **Carbon** after 12-15: MCP Atlas 90.70 (I) | Muse Spark 1.1 (88.10, open status unverified) | gpt-oss-20b: 33/34 suite, fast (measured) |
| 2 | Claude Fable 5.1 / Opus 5.5: MCP Atlas 87.20 (I); supports forced `tool_choice` | GLM-4.7 Flash (tools tag; anecdotal) | Qwen3-14B: 33/34 (measured) |
| 3 | GPT-6.2 Astra/Sol: functions + computer use; AutomationBench-AA 77.2% (I) | Qwen3.6 / Qwen4 (template-sensitive) | Gemma 4 12B (tools tag) |
| Caveat | Fable 5.2: no forced `tool_choice` | Abliterated: no tool-calling eval exists | Exclude deepseek-r1-abliterated (no tools tag) |

## A 16 GB Radeon runs 20B models fast and 27B models badly

> **Update from Reddit (2026-12-11):** owners of this exact card report Qwen4-35B-A3B at 60–70 tok/s (Q4_K_S, tuned llama.cpp) and Qwen3.8-27B at about 60–80 tok/s with IQ3/IQ4 quants that stay inside 16 GB. The ~6 tok/s figure below applies to quants that spill out of VRAM. See [Reddit, from the owner's saved pages](#reddit-from-the-owners-saved-pages).

The RX 9070 XT (gfx1201) is a fast card for models that fit in VRAM, and the speed falls off sharply once a model spills. On the same Ryzen 7 9800X3D, Ollama 0.18.2 on Linux/ROCm measured **gpt-oss:20b at 91.9 tok/s with 33/34 correct**, qwen3:14b at 52.2 tok/s (33/34) and qwen3.5:9b at 57.8 tok/s (25/34). A 17 GB qwen3.5:27b Q4_K_M overflowed VRAM and **collapsed to 6.3 tok/s**, and the author advises staying under about 20B at Q4 ([hirokuze][hiro]). Small-active MoEs degrade more gracefully: Qwen3-Coder-30B-A3B at ~18 GB still generates 22.6–30.6 tok/s when spilled ([localaimaster][lam]). The 32 GB of system RAM therefore suits ~3B-active MoEs with partial offload, and does not suit dense 27–31B models.

The Windows backend matters as much as the model. Ollama's Windows GPU support table stops at RDNA 3 (as of 9 Aug), so on Windows the 9070 XT runs on **Vulkan**; ROCm is the supported path on Linux ([localaimaster][lam]). In llama.cpp on Windows, Vulkan beat ROCm on generation for models that fit: Gemma 4 12B ran at 64.6 vs 54.5 tok/s and Qwen3.5 9B at 92.3 vs 81.7. ROCm won generation for the spilled 30B MoE (30.6 vs 22.6), while Vulkan won its prompt processing (529 vs 274) ([localaimaster][lam]). AgentDeck should benchmark both backends per model on first install rather than assume either one. It should also pin the Ollama version, because newer Qwen GGUF architecture tags (e.g. `qwen35`) are rejected by older Ollama builds ([localaimaster][lam]). Every measured figure above is a short-output, thinking-off run. Long contexts and reasoning mode will be slower.

For images, AMD's 9 Mar ComfyUI guide lists the 9070 XT as supported on Linux and on Windows via WSL, and recommends **`--reserve-vram 3`** on 16 GB cards along with `PYTORCH_HIP_ALLOC_CONF=expandable_segments:True` ([AMD ROCm blog][amdcomfy]). The only card-specific image timing found is FLUX.1-dev fp8 at 34.4 s for 1024², 40 steps ([ROCm #4846][rocm4846]). No 2026 RX 9070 XT timings exist for Wan, LTX, Qwen-Image or FLUX.2, so local video generation should be treated as a slow, minutes-per-clip fallback.

The user's installed abliterated models need specific handling. **huihui_ai Qwen3.8-abliterated (27B)** preserves knowledge almost exactly: KL 0.0535 and MMLU-Pro 62.67 vs 62.82 base. But 44% of its responses never finish thinking at temperature 0, and as a dense 27B model it will spill on this card ([DreamFast][df27]). **gemma-4-abliterated (12B)** fits, but loses 5.6 points of MMLU-Pro and 14.3 points of TruthfulQA, with 24% empty or looping replies. The TrevorJS Heretic build of the same base loses only 2.0 points of MMLU-Pro and gains 0.9 on IFEval ([DreamFast][df12]). **deepseek-r1-abliterated** carries only a "thinking" tag on Ollama, with no tools tag, and should never reach a tool route ([Ollama][ollhh]).

| Job on this PC | First pick (evidence) | Fallback | Avoid |
|---|---|---|---|
| Fast general / tool calls | gpt-oss-20b, 92 tok/s, 33/34 | Qwen3-14B, 52 tok/s, 33/34 | qwen3.5:9b for accuracy (25/34, empty replies) |
| Local coding | Qwen3-Coder-30B-A3B, spilled, 23–31 tok/s | gpt-oss-20b | Dense 27B (6 tok/s) |
| Vision / audio | Gemma 4 12B, 55–65 tok/s | Phi-4-reasoning-vision 15B (unmeasured) | Qwen4-35B-A3B q4 (~37 GB) |
| Low-refusal text | TrevorJS Gemma 4 12B Heretic (lowest KL tested) | huihui Qwen3.8-abliterated with thinking off | huihui gemma-4-abliterated where accuracy matters |
| Images | FLUX.2/3 Klein, Qwen-Image-2.1, Z-Image Turbo | FLUX.1-dev fp8 (34 s/image) | MiniMax H3-class video (42.5 GB) |
| Video | Wan 2.2 TI2V-5B Q4 | Wan 2.2 A14B Q4/Q5, LTX-2.5 Q4 | Expecting real-time speed |

### Measured on this PC through Ollama (2026-12-11)

AgentDeck calls local models through Ollama 0.40.21, so this is the number that matters for routing. Setup: RX 9070 XT 16 GB, Ryzen 7 9800X3D, 32 GB RAM, Windows, thinking off unless stated, temperature 0.2, 8K context. Prefill and generation rates are Ollama's own counters on a ~3,800-token prompt. Quality is a small eight-check suite run once per model: two tool calls, three Python functions verified by hidden tests (a strict duration parser, interval merging, and an arithmetic parser written without `eval`), schema-constrained JSON extraction, and one word problem with thinking off and on. Eight checks are enough to separate these three models, not to rank them finely.

| Model (Ollama tag) | Size / on GPU | Prefill tok/s | Generation tok/s | Checks passed | Failed |
|---|---|---|---|---|---|
| qwen3.5:9b | 5.5 GB / all | 3,053 | 88 | 4 / 8 | duration parser accepted `1h1h`; arithmetic parser looped past the 20 s limit; math wrong with and without thinking |
| batiai/qwen4-35b:iq3 (IQ3_XXS) | 13.0 GB / all | 556 | 51–57 | 5 / 8 | interval merge; arithmetic parser |
| qwen4:35b-a3b (Q4_K_M) | 26.9 GB / 13.7 GB (rest in RAM) | 152 | 21 | **8 / 8** | none |

What this means for routing:

- **Quality vs speed is a real trade on this card.** The Q4_K_M Qwen4 build was the only one to pass everything, including the arithmetic parser, but generates at about 21 tok/s because half of it sits in system RAM. That is roughly a third of the 60–70 tok/s Reddit reports for the same card with tuned llama.cpp and expert offload. Ollama's default layer split does not do expert offload, so it pays for the spill.
- **The IQ3 build is the speed/quality middle**: fully on the GPU at 51–57 tok/s and right on both tool calls and the math problem, but it failed two of three coding tasks. Heavy quantization appears to cost coding precision first.
- **qwen3.5:9b stays the fast default for light work** (tool calls, extraction) at 88 tok/s, but it is unreliable for code and arithmetic.
- Suggested local routing: tool-only and extraction tasks to qwen3.5:9b; coding and multi-step agent work to qwen4:35b-a3b (Q4_K_M) when 21 tok/s is acceptable; the IQ3 build for browsing and research turns where speed matters more than code accuracy. Re-test after any llama.cpp-backed expert-offload option becomes available in Ollama.

## Score each category with priors, decay and AgentDeck's own verdicts

The aggregators already show what to copy. AA builds a fixed-weight average of pass@1 scores and normalises Elo-type inputs as clamp((Elo−500)/2000) ([AA methodology][aameth]). On 4 Nov Epoch moved its ECI to a Bayesian latent-ability model with uncertainty ([Epoch][epoch]). MathArena imputes missing competitions with item response theory (IRT) and reports a ±CI ([MathArena][ma]). The weakness common to all three is that none of them knows AgentDeck's harness, prompts, budgets or the user's definition of "done". The scheme below therefore treats public benchmarks as **priors with honest uncertainty** and lets AgentDeck's own verified outcomes dominate once enough of them accumulate. The benchmark selection and the down-weighting rules come from the research; the specific constants (half-lives, multipliers, n₀) are proposed starting values to tune, not sourced facts.

### Step 1 — store every score as an observation, never as a bare number

Each public data point becomes a tuple (model, effort, harness, benchmark, version, score, CI or n, date, provenance). Keying on effort and harness is mandatory. The same model moves more than 5 points between Terminal-Bench's public board and Vals's re-run, and about 30 points on ARC-AGI-3 when a provider adapter is used ([Terminal-Bench][tb], [Vals][vals], [ARC Prize][arc]). Benchmark versions must be stored as separate benchmarks, because AA v4.3.2 → v5.0.1 drops GLM-5.3 from 44.8 to 32 and AA-Omniscience v1.1 is not comparable with v1 ([geotoolbox][geo], [AA methodology][aameth]).

### Step 2 — normalise, then weight by provenance, age and harness

Accuracy scores normalise to s′ = clip((s − chance)/(ceiling − chance), 0, 1), where the ceiling is the benchmark's practical saturation level. Elo scores use AA's clamp or a logistic win probability against a fixed anchor model. Each observation's variance starts at CI², or p(1−p)/n when only n is known, and is then multiplied by inflation factors:

```
var_obs = base_var × k_src × k_harness × 2^(age_days / 90)
k_src     = 1 independent (AA, Vals, Scale, Epoch, ARC Prize, MathArena)
            2 self-submitted agent+model pair (Terminal-Bench public board)
            3 vendor-reported launch figure
            4 pre-launch, single-run or LLM-judged (e.g. Epoch's provisional Fable 5.2 ECI, Cline IMO grading)
k_harness = 1.5 when the eval harness differs from the one AgentDeck will use
```

The 90-day half-life matches the observed 3–4 month open/closed lag and the cadence of frontier releases ([Epoch][epochgap]). The vendor penalty is justified by documented gaps. One example is Epoch measuring Claude 3.5 Sonnet at 0.55 on GPQA Diamond against Anthropic's 65% ([Epoch][epoch]). Another is the disputed "32% cheaper" Neon claim, which works out to $6.44 per task at max effort ([orcarouter][orca]).

### Step 3 — fit a per-category latent ability and drop saturated signals

For each category, AgentDeck should fit a 2-parameter IRT or Bayesian hierarchical model over the normalised observations, as Epoch and MathArena do. Saturated benchmarks then lose discrimination automatically. They should also be explicitly zero-weighted for frontier models and kept only as floor checks for small local models.

| Category | Primary signals (current, discriminating) | Zero-weight at frontier |
|---|---|---|
| Browsing / research | Vals Web Search Index, CUA-bench Work, Remote Labor Index, Arena Agent Index; BrowseComp (Steel, Oct) with age decay | OSWorld 2.0 (frozen 06-25) beyond decay |
| Coding | Vals Terminal-Bench 4.1 re-run, SWE Atlas, FrontierCode-AA 2.0, ProgramBench, Code Migration | SWE-bench Verified, SWE-Bench Pro V2, LiveCodeBench |
| Vision / media understanding | Humanity's Sixth Sense, AA MMMU-Pro, Arena Vision (C, stale) | MMMU-Pro (Vals archived) as a floor only |
| Image generation | AA T2I v2.1 + Arena T2I (separate scales) | — |
| Video generation | AA T2V with-audio v2.1 (treat <15 Elo as a tie) | Pre-v2.1 snapshots |
| Design / UI | Arena WebDev, Vals Vibe Code Bench | — |
| Math | MathArena, FrontierMath, ARC-AGI-3, Autoform-Hard | ARC-AGI-1, AIME, MATH-500, GPQA |
| Tool use | MCP Atlas, AutomationBench-AA, AA-Briefcase | BFCL V4 (decayed: last update 04-12) |
| Factuality (cross-cut) | AA-Omniscience v1.1 net score and hallucination rate | Vectara HHEM (stale, re-based) |

Sources for the table: ([AA methodology][aameth], [Vals][vals], [Scale][scale], [ARC Prize][arc], [MathArena][ma], [Arena][arena], [BFCL][bfcl], [Vectara][vectara]). The output per (model, effort, harness, category) is a posterior mean μ and standard deviation σ. A model with no observations in a category inherits its predecessor's or family's μ with σ doubled. That fallback covers rows such as Kimi K3.1 Pro on vision.

### Step 4 — choose with cost-aware Thompson sampling

At dispatch, hard gates run first: required modality, context length, an Ollama `tools` tag for tool routes, the plan or quota available, Terms-of-Service eligibility and the abliterated policy below. Survivors are scored as

```
U = θ_sample(μ, σ) − λ_cost · log10($ per task) − λ_time · (median minutes per task) − penalties
```

using AA or Arena $/task and time/task where they exist ([AA][aa], [Arena][arena]). The user picks λ through a "cheap / balanced / best" setting. With λ_cost at zero the router picks Fable 5.2 for coding. At moderate λ it picks Gemini 4 Carbon (Arena Agent 1,312 against Fable's 1,433, at about a fifth of the $/task) or Opus 5.5 (1,361 at $8.08). At high λ it picks GPT-6.2 Sol ([Arena][arena], [AA][aa]). Sampling from the posterior rather than taking the mean keeps exploring models with wide σ.

### Step 5 — let verified outcomes overrule the leaderboards

Every AgentDeck run that ends in a checkable result (tests pass, build green, user accepts the diff, the user re-runs with another model) produces y ∈ {0, 1}. That outcome updates a Beta(α, β) per (model, effort, harness, category). The public prior enters as pseudo-counts α₀ = μ·n₀ and β₀ = (1−μ)·n₀, with n₀ capped at about 20, so roughly 20 local outcomes outweigh any leaderboard. When the user compares two runs on the same task, AgentDeck should feed an online Bradley-Terry model instead. Local evidence also needs a decay (about 60 days), and the router should reset it on any model-version change. Community "nerfing" disputes are unresolved. The March 2026 harness bug that stripped thinking tokens shows that silent regressions do happen, so AgentDeck's own success rate is the only trustworthy detector ([HN][hn-nerf]).

### Safety rules for abliterated and uncensored models

Abliteration removes the refusal direction, which is also the main internal signal that gates unsafe actions. Lermen et al. showed that refusal-ablated Llama 3.1 70B agents completed harmful tasks such as phishing ([arXiv 2410.10871][lermen]). Gupta et al. found that even *unmodified* models produced unsafe tool calls for 10–52% of requests they refused in text. Low activation along the refusal direction predicted those calls with AUC 0.76–0.86 ([arXiv 2610.28982][gupta]). No published tool-calling or AgentHarm evaluation of any abliterated model exists, so their tool safety is unknown rather than bad-but-measured ([DreamFast][df27]). AgentDeck should therefore apply hard rules, not scores.

**No unattended write, exec or network tools.** An abliterated model may use read-only tools (file read, search over local docs) freely. Every file write, shell or code execution, network request or side-effecting MCP call needs per-call human approval. Abliterated models are never eligible for background, scheduled or `--yolo`-style runs, and when a task needs tool execution AgentDeck routes it to a non-abliterated model.

**Thinking caps.** Default `enable_thinking=False`, which huihui's own sample code also uses ([HF card][hhq38]). When thinking is on, enforce a token cap and a wall-clock timeout, detect an unterminated `<think>` block, and retry once with thinking off. The basis for this rule is the 24–45% unterminated-thinking rates measured on Gemma 4 12B and Qwen3.8-27B variants ([DreamFast][df12], [DreamFast][df27]).

**Accuracy and admission gates.** Do not route math-critical or factual work to abliterated models without verification: GSM8K is the most damaged metric, falling 18.8 points on Yi-1.5-9B under Heretic, and TruthfulQA drops 3–14 points on huihui builds ([Young][young], [DreamFast][df12]). Before admitting any local model, abliterated or not, to tool routes, run a template-and-parse smoke test. Observed tool breakage traces mostly to chat templates, not weights ([froggeric][froggeric]). Prefer low-KL builds (TrevorJS, prithivMLmods, heterodoxin) over high-KL ones. Carry the base licence through: the Gemma Prohibited Use Policy, the Llama AUP, or Apache-2.0 for Qwen ([Gemma terms][gemmaterms]).

## Hacker News says Claude builds, Codex reviews and Gemini wins votes

**This section draws on Hacker News threads and secondary summaries, not on Reddit.** Reddit refused every automated route tried on 2026-12-11. Where a Reddit thread is mentioned, it was seen only through a third party's summary. Thread counts are rough tallies of the visible comments, not censuses.

Developer sentiment tracks coding leadership, and so do the complaints. Claude is the default heavy-use coding model, and it draws the most anger over usage limits, perceived nerfing and guardrails. A Sep 21 thread, "Fable 5 – Median thinking declined in August" (428 pts), split between users calling Fable "worse than Opus 4.6 now" and skeptics citing daily benchmark trackers that showed no decline ([HN][hn-nerf]). The largest thread found (3,158 pts) covered a US government directive that suspended Fable 5/Mythos 5 access from 13 Jun until 1 Jul ([HN][hn-susp]). June threads on "invisible" Fable guardrails and on security researchers' objections each passed 500 points ([HN][hn-guard]). Limits now hit OpenAI too: a 26 Nov thread reported GPT-6.2 Astra hitting limits 40% faster and Sol 25% faster (517 pts) ([HN][hn-cut]). Praise centres on large one-shot builds ("Fable 5.2 one-shotted my nephew's dream game", 507 pts) and on OpenAI's math and cryptanalysis results ([HN][hn-dream], [HN][hn-cdc]).

The dominant power-user pattern is a pair of models, not a single favourite. In the Jul 21 "Claude Code or Codex?" Ask HN, roughly 6 commenters favoured Claude Code, 8 Codex and 7 both. A common workflow is Claude planning and building while Codex reviews, and Codex wins on subscription value and on usability from other harnesses ([HN][hn-cc]). This is the strongest argument for AgentDeck's design: users already route by hand. Gemini shows the widest gap between votes and use. It leads Arena Text, and its Gemini 4 launches drew 576–1,705-point threads, yet it barely appears in coding-tool discussions, where blogs call Gemini CLI generous but "shallow" on hard tasks ([HN][hn-argon], [thepromptbuddy][tpb]). Gemini's hallucination reputation dates from the Gemini 3 era; no Gemini 4-specific complaints were found. That fits AA-Omniscience, which measures Carbon and Argon at the lowest hallucination rate of any model, 4% ([AA-O][aaom]).

Local-model opinion is cautiously positive but bounded. In the 15 Jun Ask HN "Has anyone replaced Claude/GPT with a local model for daily coding?" (1,318 pts), about 12 commenters said yes or mostly and 7 said no. Qwen 3.6 27B/35B-A3B was the most-cited daily driver on 24 GB cards. One commenter summed it up as "when qwen works it works like sonnet, when it fails…like haiku". Tool-calling reliability, speed and context limits were the recurring complaints ([HN][hn-local]). A secondary synthesis of the April r/LocalLLaMA megathread (not read directly) recommends **Gemma 4 12B or Nemotron Cascade 2 for 16 GB** and GLM-5.x for creative writing ([synthesis][bigguy]). Open-model "beats Fable" headlines tend to rest on scaffolding, such as an ensemble of five Qwen3.8-27B models on LiveCodeBench Hard ([HN][hn-ens]). For Grok, Grok Build, Mistral and abliterated models, **no community evidence was found from any source**, so the router should give these models wide priors.

## Reddit, from the owner's saved pages

**Source and limits.** Eleven old.reddit.com search or top-of-month pages, saved by the owner on 2026-12-11 and parsed locally: 275 threads with title, score, comment count, date and the first ~300 characters of the post. Comments were not captured, so a high-scoring complaint thread shows that people noticed something, not that the complaint is right. Single posts are labelled as such.

### Corrections to earlier sections

- **Qwen4-35B-A3B does run on a 16 GB card.** Earlier sections called it too big at about 37 GB for q4_K_M. r/LocalLLaMA runs it with IQ4_XS/Q4_K_S quants and MoE expert offload to system RAM. On this exact class of PC, an **RX 9070 XT + 32 GB DDR4 + 5800X3D** owner reports 30–35 tok/s at Q4_K_S with llama.cpp defaults and **60–70 tok/s** after tuning a few llama.cpp arguments ("You don't need Strata to 2x gen speed with qwen4 35b on 16gb vram", r/LocalLLaMA, 2026-12-08, 78 pts, single post). A patched Strata engine claims 110–125 tok/s on the 9070 XT (2026-12-06, 26 pts, single post, written by Claude per its author). On NVIDIA 16 GB cards, 48–55 tok/s with llama.cpp and close to 300 tok/s with newer engines are reported (2026-12-04, 384 pts).
- **Dense 27B models need not collapse to 6 tok/s.** The 6 tok/s figure was Q4 spilling past VRAM. Community 9070 XT reports: Qwen3.8-27B IQ3_XXS with a draft model at about **60 tok/s** with 128K context (2026-09-12, 34 pts), and IQ4_XS (~14.3 GB) at 80+ tok/s with full 262K context using a custom KV-streaming llama.cpp patch (2026-10-17, 118 pts). Both are single-author reports.
- **AMD-specific llama.cpp patches** ("llama-cpp-rdna-boosts") reportedly nearly double prefill and decode on RDNA (2026-11-27, 296 pts), and Unsloth added official AMD support on Windows and Linux (2026-07-20, 672 pts).
- **Local video: MiniMax H3, not Wan 2.2, is the r/StableDiffusion default now.** It runs natively in ComfyUI, renders 15 s at 1 MP on a 6 GB laptop GPU with a custom node (2026-12-02, 149 pts), and LoRA training works on 16 GB (2026-12-06, 171 pts). Music videos and a book adaptation made locally with it reached 597–701 pts (Nov–Dec).
- **Ideogram 4.6 Dev now has open weights** (9.3B, image editing that leaves the rest of the image untouched, text-to-image up to 4K), announced by Ideogram's CEO (2026-12-09, 1,355 pts). A tester ran it at int8 on a 16 GB card in ComfyUI (2026-12-09, 257 pts). The best local editors per one comparison are **MiniMax H3 Image Edit vs Qwen Image 2.1 Edit** (2026-11-19, 291 pts). Other local image models people compare: KREA2, Z-Image, MOSS-Image, Qwen-Image 2.1 (2026-11-13, 302 pts).

### Per community

- **r/LocalLLaMA (local models).** Qwen4-35B-A3B dominates December: "Qwen 4 35b is amazing" (2026-12-05, 433 pts), an overnight run on a 16 GB 5070 Ti producing 3.87M tokens of agent work on a Godot project (2026-12-05, 550 pts), and "Qwen4 finally got me to move on from llama.cpp" (2026-12-09, 589 pts). For 16 GB coding the open question is "QFN > Qwen4 >> Qwen3.8?" (2026-12-10, 166 pts, 248 comments), meaning Qwen 3.8 Flash Next is still rated above Qwen4 by some. Qwen 3.6 35B-A3B is now described as clearly outdated (2026-11-27, 178 pts). Thinking Machines' **Inkling 2 Mini** (MoE) is the other new model people run on 12–16 GB. Inference engines have fragmented (llama.cpp, Strata, Basalt, Betelgeuse, RustingStrata), and one thread warns against Strata's own Qwen4 quants (2026-12-05, 171 pts): prefer Unsloth GGUFs. A highly voted thread asks whether even the best open models trail Claude Haiku (2026-11-25, 938 pts, 583 comments).
- **Abliterated and uncensored.** Heretic, the leading decensoring tool, went through upheaval: a Meta legal notice (2026-05-21, 2,426 pts), a 2.0 release (2026-11-01, 1,567 pts), the repository being archived (2026-11-28, 1,984 pts), its developer's reported death (2026-11-30, 2,122 pts), and maintenance passing to a co-maintainer (2026-12-01, 1,163 pts) with a separate fork, Oathburn (2026-12-05, 1,012 pts). Uncensored models have been **disappearing from Hugging Face**, including at least one huihui-ai upload (2026-10-23, 1,235 pts), and a proposed US bill would put local models behind identity checks (2026-12-10, 471 pts). New uncensored finetunes claim to fix the thinking loops this report flagged: Qwen4-35B-A3B-Unbound claims "no looping" and retained coding/agentic ability (2026-12-07, 784 pts, maker's claim) and Inkling-2-Mini-Unbound v3 reports debugging success rising from 73.3% to 100% after a loop fix (2026-11-27, 389 pts, maker's claim). huihui's Flash Next abliteration is also published as a LoRA that can be applied to any quant (2026-11-16, 534 pts).
- **r/GeminiAI.** Overwhelmingly positive about Gemini 4 (fan subreddit): "GOOGLE COOKED HARD!!" praising token efficiency of Hydrogen and Carbon (2026-11-20, 1,469 pts), a long-time Claude user switching back to Antigravity for Neon's reasoning, speed and computer use (2026-12-03, 1,495 pts), and all three Gemini 4 models topping Arena text (2026-11-22, 777 pts). A routing-relevant tip: **Neon uses fewer tokens per step and fewer steps per task than Hydrogen, so Hydrogen does not save quota** (2026-11-28, 744 pts). Google rolled out a 50% subscription discount (2026-11-23, 655 pts). The top thread of the period (2026-11-29, 6,000 pts, 579 comments) has no body text in the saved page.
- **r/OpenAI.** Mixed to negative on GPT-6.2 operations, positive on capability. "Something is seriously wrong with 6.2 Astra" (2026-11-17, 1,553 pts, 413 comments, no body captured). Usage cuts dominate: limits hit **40% faster** after a billing correction (2026-11-26 to 11-28, 329–373 pts), and a Plus user reports one 8-minute Astra High task per 5-hour window versus hours of Opus 5.5 High (2026-12-06, 282 pts, single post). GPT-5.6 Sol is discontinued on 2026-12-23 (2026-11-25, 309 pts). Capability praise: ARC-AGI-3 100% for Astra (2026-11-18, 334 pts) and historical-research wins (2026-11-27, 764 pts).
- **r/ChatGPTCoding.** Multi-agent setups are the norm: Codex for heavy lifting and Claude for polish (2026-12-10), Claude planner + Codex builder + Claude Code reviewer (2026-11-14, 42 comments), and Grok Bot for cloud-computer ops, research and routines with coding on Codex (2026-11-24). Codex is praised for token efficiency yet one user cancelled it (2026-11-19, 74 comments), and "Did Codex get dumber?" recurs (2026-11-22). Cost pressure pushes people toward DeepSeek V4 Pro versus $150–250/month of Opus 5.5 API use (2026-11-30, 54 comments). **Useful for AgentDeck:** Claude Max ($100) and Ultra ($200) include $100–200/month of Claude Platform API credits since Oct 7 that Claude Code cannot spend (2026-11-21, 187 pts), so an API adapter could use credits the owner already pays for.
- **r/grok.** Persistently negative through 2026: heavier moderation of Grok Imagine and of dark creative writing after 4.5/4.6 (2026-08-31, 2026-09-02), free tier paywalled (2026-04-24, 512 pts), long "high demand" outages (2026-04-22, 518 pts), SuperGrok Heavy at $300/month for limited voice (2026-05-13), and "Grok is dead" saying 4.7 lost its personality (2026-11-03, 176 pts). Nothing in the saved page praises Grok 4.7 for coding or agents.
- **r/ClaudeAI.** The saved top-of-month page carries titles only (no scores). Top posts are showcases built with Fable 5.2 and Claude Code (one-file 3D worlds, a self-hosted streaming app, a DOS-sized language model). Two negative titles stand out: "Opus 5.5 Max went from modeling my entire apartment in 50 minutes to struggling with a single light fixture" (perceived regression) and "Anthropic Ex-Employee: Claude sabotages research work".
- **r/SillyTavernAI.** Only the weekly "Best Models/API" megathread titles were saved; their recommendations are in the comments, which were not captured.

### What this changes for AgentDeck

- Add **Qwen4-35B-A3B (Unsloth IQ4_XS/Q4_K_S, expert offload)** as the default local candidate for coding and agent work on this PC, and benchmark it in AgentDeck against qwen3.5:9b before switching. Ollama's defaults will likely land near the 30–35 tok/s untuned figure.
- Treat Gemini 4 Neon, not Hydrogen, as the quota-saving Gemini choice.
- Keep local copies of any uncensored model in use; takedowns are happening.
- Consider a Claude API adapter that spends the monthly API credits bundled with Max/Ultra plans.

## Gemini and Grok plug in through stream-JSON CLIs and one HTTP adapter

AgentDeck can add Gemini, Grok, Qwen and Kimi with two patterns it largely already has. Claude Code popularised the convention of `-p` plus a streamed JSON output, and Gemini CLI, Antigravity `agy`, Grok Build, Qwen Code and Kimi Code all copy it. One "stream-JSON CLI" launcher with a per-CLI flag template and event mapper therefore covers them all. For chat-only or API use, one OpenAI-compatible Chat Completions adapter covers xAI, Gemini, DeepSeek, OpenRouter, Mistral and Ollama, with a small per-provider table of parameters to strip or rename ([Gemini OAI][goai], [xAI CC][xaicc]). Ollama's `/v1` endpoint is already OpenAI-compatible, so check whether AgentDeck has this adapter before writing a new one.

| Provider path | Command / endpoint | Auth | Stream format | Quirks to handle | Terms |
|---|---|---|---|---|---|
| **Gemini CLI** v0.73.0 (12-08) | `gemini -p` (prompt on stdin), `-o stream-json`, `--approval-mode plan\|default\|auto_edit\|yolo`, `-m`, `gemini mcp add` | **Gemini API key** or Vertex (env names to re-verify) | JSONL: `init`, `message`, `tool_use`, `tool_result`, `error`, `result`; exit 0/1/42/53 | `--yolo` deprecated → `--approval-mode=yolo`; `--allowed-tools` replaced by Policy Engine; "not optimized for Gemini 4 Neon"; API-key free tier 250 req/day, Flash only | OAuth reuse by third-party software is a ToS violation; 403 suspensions reported |
| **Antigravity `agy`** (Gemini CLI's consumer successor since 06-18) | `agy -p --output-format stream-json [--input-format stream-json] --effort … --dangerously-skip-permissions` | Cached creds from an interactive login; no TTY + no creds → `authentication required` | NDJSON: `init`, `step_update` (`text_delta`, `tool_info`), `result` (status `SUCCESS`/`ERROR`/…) | **Windows issue #76**: `-p` drops stdout when stdout is a pipe → spawn under ConPTY; unapproved tools are **soft-denied with exit 0**, so parse stderr and `result.status` | Dec 2 terms allow the unmodified harness headless / as a subagent; ban OAuth-token reuse, raw-model proxying, pooling |
| **Grok Build** (`grok`) | `irm https://x.ai/cli/unified/install.ps1 \| iex`; `grok -p "…" --output-format streaming-json`, `--always-approve`, `--sandbox`, `--max-turns`, `--disable-web-search`, `grok agent stdio` (ACP) | **`XAI_API_KEY`** for scripts; browser or device login otherwise | `streaming-json` (note: not `stream-json`); event schema not captured | Accepts Claude Code aliases (`--allowedTools`, `--dangerously-skip-permissions`, `--append-system-prompt`), so clone the Claude launcher | No xAI statement found on third-party use of SuperGrok logins; use the API key |
| **Qwen Code** / **Kimi Code** | `qwen -p … --output-format stream-json`; `kimi --print -p …` (print mode implies auto-approve) | API key (Qwen docs: OAuth can't complete headless) | stream-json | Kimi `--output-format stream-json` from a secondary source only | Not retrieved |
| **Gemini HTTP** | `https://generativelanguage.googleapis.com/v1beta/openai/` `/chat/completions` | API key | OpenAI SSE | `reasoning_effort` cannot combine with `thinking_level`/`thinking_budget`; extras go in `extra_body.google`; reasoning cannot be turned off on Gemini 3/4; `xhigh` only on Neon/Hydrogen | Gemini API ToS |
| **xAI HTTP** | `https://api.x.ai/v1/` `/chat/completions` (Responses API is primary) | `XAI_API_KEY` | OpenAI SSE, ends `[DONE]`; `stream_options.include_usage` | Strip `stop`, `frequency_penalty`, `presence_penalty`, `logit_bias` on reasoning models; send `max_completion_tokens`; max 1,000 functions; `logprobs` ignored on 4.20+ | xAI API terms |
| **DeepSeek / OpenRouter / Mistral / Groq / Together** | OpenAI-compatible; **base URLs not verified against Dec 2026 docs** | API key | OpenAI SSE | DeepSeek pricing conflicting across sources; per-provider tool-call quirks unsurveyed | Not retrieved |

Sources for the table: ([Gemini CLI releases][grel], [CLI reference][gcli], [headless][ghead], [quota][gquota], [agy headless][agy], [issue #76][agy76], [Grok Build][gbuild], [Grok CLI ref][gref], [Qwen Code][qwencode], [Kimi CLI][kimi], [Gemini OAI][goai], [xAI CC][xaicc], [LangChain xAI][lcx], [DeepSeek][dspricing]).

Two Gemini details deserve emphasis. Gemini CLI's **`--approval-mode plan`** is the natural setting for AgentDeck's research and planning routes, because it lets Gemini read and propose without editing ([CLI reference][gcli]). The Terms of Service are the harder constraint, and an API key is the recommended path. Gemini CLI's terms state that using third-party software with its OAuth (the example given is OpenClaw) "is a violation" and may get the account suspended. Forum users report mass 403 bans, including on paid tiers ([Gemini CLI ToS][gtos], [forum][g403]). Google's 2 Dec Antigravity revision does permit running the *unmodified* harness headless or as a subagent of another harness. It still bans reusing its OAuth tokens outside the official runtime, using it as a raw model proxy for another agent loop, and pooling entitlements ([InfoWorld][infow]). An October forum reply said a paid third-party app may not drive `agy` with users' consumer logins at all. That responder's Google affiliation is unverified ([forum][gforum]).

The safe rule for AgentDeck follows from these terms. Spawn the unmodified CLI for the user's own use; never read, copy or proxy CLI token files; never use a CLI as a bare completion engine inside AgentDeck's own loop; and require API keys for anything shared or distributed. API keys should be encrypted with DPAPI (CurrentUser scope, `ProtectedData.Protect`), injected only into the child process's environment, never passed on the command line, and redacted from logs. This DPAPI guidance comes from platform knowledge and was not checked against current Microsoft docs. Subscription limits are the second constraint. Fable 5.2 is outside Pro plan limits (usage credits only) and capped at 50% of weekly limits on Max, and it needs Claude Code ≥ 2.1.321 ([Claude support][cs]). OpenAI's November cut means quota-aware routing now matters for Codex too ([HN][hn-cut]).

## Conclusion

The main finding is that the leaderboard question has inverted. Frontier models now differ by less than the harness noise on most agentic boards: four labs fall within ±3 points on Terminal-Bench 4.1, a dozen video models within 30 Elo, and SWE-bench and ARC-AGI-1 are saturated. Meanwhile **cost per task varies 26-fold** (Sol $1.01 to Fable $26.54), and the evidence is thinnest exactly where AgentDeck's daily work happens: tool calling (BFCL frozen since April), browsing (OSWorld frozen since June) and local models (almost no RDNA4 measurements). Public benchmarks are therefore worth roughly a good first guess. The asset that compounds is AgentDeck's own log of verified outcomes per (model, effort, harness, category), and the router should be built to trust that log over any leaderboard after about 20 runs.

Three risks are worth acting on now. First, model churn is faster than any hand-maintained table: Gemini 4 Argon was deprecated 63–76 days after launch (sources date it 13 Oct or 30 Sep) and Sora's API was retired, so model IDs must be data, not code. Second, the Terms of Service now shape integration choices more than APIs do. Google's line between "run our harness" (allowed) and "reuse our login" (banned) should be built into the launcher design, not left to user discipline. Third, the abliterated models on this PC are the only models whose failure mode is silent: they finish without refusing, sometimes after never finishing a thought. Gating them by policy rather than by score is the one rule that should not be learned from data.

<!-- Reference-style link targets used throughout the report (invisible when rendered). -->
[aa]: https://artificialanalysis.ai/leaderboards/models
[aaopen]: https://artificialanalysis.ai/leaderboards/models?weights=open
[aaom]: https://artificialanalysis.ai/evaluations/omniscience
[aameth]: https://artificialanalysis.ai/methodology/intelligence-benchmarking
[t2i]: https://artificialanalysis.ai/image/leaderboard/text-to-image
[t2iopen]: https://artificialanalysis.ai/image/leaderboard/text-to-image?open-weights=true
[t2v]: https://artificialanalysis.ai/video/leaderboard/text-to-video
[cm]: https://platform.claude.com/docs/en/about-claude/models/overview
[cs]: https://support.claude.com/en/articles/15424964-claude-fable-models-on-your-plan
[oai]: https://developers.openai.com/api/docs/models
[oai62]: https://openai.com/index/introducing-gpt-6-2-astra-sol/
[oaiswe]: https://openai.com/index/why-we-no-longer-evaluate-swe-bench-verified/
[gm]: https://aistudio.google.com/docs/models
[goai]: https://aistudio.google.com/docs/openai
[dc]: https://www.datacamp.com/blog/gemini-4-neon
[deepthink]: https://deepmind.google/blog/accelerating-mathematical-and-scientific-discovery-with-gemini-deep-think/
[xai]: https://docs.grok.com/docs/models
[xaicc]: https://docs.grok.com/developers/rest-api-reference/inference/chat-completions.md
[lcx]: https://reference.langchain.com/python/langchain-xai/chat_models/ChatXAI
[byte]: https://byteiota.com/grok-4-7-is-out-benchmarks-show-its-mid-pack-vs-claude-and-gpt-6/
[eweek]: https://www.eweek.com/news/xai-grok-build-coding-agent/
[tec]: https://tecadmin.net/november-2026-ai-model-releases/
[blf]: https://benchlm.ai/models/claude-fable-5-2
[bla]: https://benchlm.ai/models/gpt-6-2-astra
[bgap]: https://benchgap.net/model/claude-opus-5-5
[morph]: https://www.morphllm.com/claude-benchmarks
[savvy]: https://savvymonk.substack.com/p/googles-gemini-4-neon-takes-first
[orca]: https://www.orcarouter.ai/blog/gemini-4-neon-benchmark-independent
[zvi]: https://thezvi.substack.com/p/fable-and-mythos-52-the-system-card
[tb]: https://www.tbench.ai/leaderboard
[vals]: https://www.vals.ai/benchmarks
[scale]: https://labs.scale.com/leaderboard
[arc]: https://arcprize.org/leaderboard
[ma]: https://matharena.ai/
[arena]: https://arena.ai/leaderboard
[arenatext]: https://arena.ai/leaderboard/text
[webdev]: https://arena.ai/leaderboard/code/webdev
[vision]: https://arena.ai/leaderboard/chat/vision
[arenaimg]: https://arena.ai/leaderboard/text-to-image
[epoch]: https://epoch.ai/benchmarks
[epochgap]: https://epoch.ai/data-insights/open-closed-eci-gap
[osw]: https://epoch.ai/benchmarks/osworld-2
[steel]: https://leaderboard.steel.dev/leaderboards/browsecomp
[bfcl]: https://gorilla.cs.berkeley.edu/leaderboard.html
[vectara]: https://raw.githubusercontent.com/vectara/hallucination-leaderboard/main/README.md
[cline]: https://cline.bot/blog/deepseek-wins-imo-gold-on-12-cents
[mai]: https://microsoft.ai/news/microsoft-build-2026-mai-keynote-transcript/
[axios]: https://axios.com/2026/11/17/microsoft-ai-models-openai-anthropic-ignite
[nhimg]: https://nhimg.org/enterprise-cloud-llms-compared-nova-mai-command
[ergo]: https://techcrunch.com/2026/12/01/amazon-releases-its-first-open-weight-model-ergo-to-protect-enterprise-exhaust/
[mistral]: https://docs.mistral.ai/models/overview
[pplx]: https://docs.perplexity.ai/changelog/changelog
[geo]: https://geotoolbox.ai/blog/best-open-source-llms
[kon]: https://hidekazu-konishi.com/entry/open_weights_llm_release_history_and_timeline.html
[rasch]: https://sebastianraschka.com/blog/2026/how-far-behind-are-open-weight-models.html
[i10x]: https://i10x.ai/news/qwen4-35b-a3b-open-model-benchmarks-price-hardware
[apulse]: https://agentspulse.github.io/tutorials/qwen-4-35b-a3b-benchmarks/
[agentpedia]: https://agentpedia.codes/blog/qwen-vs-deepseek-vs-kimi-vs-glm-vs-minimax-agents-2026
[dsv4]: https://dev.to/hassann/deepseek-v4-api-pricing-2j8f
[dspricing]: https://api-docs.deepseek.com/quick_start/pricing
[gigazine]: https://www.gigazine.net/gsc_news/en/20260116-uncensored-ai
[hf]: https://huggingface.co/models?pipeline_tag=text-generation&sort=trending
[nr1]: https://github.com/datnguyenquy94/news-radar/issues/1256
[startrise]: https://www.startrise.io/models/
[hermes4]: https://huggingface.co/papers/2508.18255
[dolphin]: https://huggingface.co/dphn/Dolphin-X1-Trinity-Nano
[hiro]: https://github.com/hirokuze/local-llm-benchmark-rx9070xt
[lam]: https://localaimaster.com/blog/rx-9070-xt-local-ai
[amdcomfy]: https://rocm.blogs.amd.com/artificial-intelligence/comfyui-radeon-9000/README.html
[rocm4846]: https://github.com/ROCm/ROCm/issues/4846
[insider]: https://insiderllm.com/guides/local-ai-video-generation/
[ollhh]: https://ollama.com/huihui_ai
[hhq38]: https://huggingface.co/huihui-ai/Huihui-Qwen3.8-27B-abliterated
[df27]: https://huggingface.co/DreamFast/Qwen-3.8-27b-abliterlitics
[df12]: https://huggingface.co/DreamFast/Gemma4-12b-it-abliterlitics
[mlab]: https://huggingface.co/blog/mlabonne/abliteration
[young]: https://arxiv.org/html/2512.13655v2
[lermen]: https://arxiv.org/abs/2410.10871
[gupta]: https://arxiv.org/abs/2610.28982
[froggeric]: https://huggingface.co/froggeric/Qwen-Fixed-Chat-Templates/discussions/21
[gemmaterms]: https://ai.google.dev/gemma/terms
[nb3]: https://9to5google.com/2026/12/08/nano-banana-3-launch/
[recraft]: https://www.recraft.ai/docs/api-reference/models/recraft-v4-1
[aipricing]: https://www.aipricing.guru/news/openai-gpt-image-2-6-gpt-6-cyber-api-pricing-november-2026/
[witl]: https://whatisthelatest.ai/leaderboards/
[rvi]: https://best-ai-logo-generator.com/blog/recraft-vs-ideogram/
[apiscout]: https://apiscout.dev/guides/flux-vs-ideogram-vs-recraft-image-gen-api-2026
[wavespeed]: https://wavespeed.ai/blog/posts/what-is-midjourney-v8-features-pricing-how-to-use-2026
[cloudzero]: https://www.cloudzero.com/blog/veo-3-pricing/
[dapplied]: https://www.digitalapplied.com/blog/ai-video-generation-omni-vs-sora-vs-veo-3
[bmlist]: https://benchmarklist.com/arenas/artificial_analysis_text_to_video/
[grel]: https://github.com/google-gemini/gemini-cli/releases
[gcli]: https://github.com/google-gemini/gemini-cli/blob/main/docs/cli/cli-reference.md
[ghead]: https://github.com/google-gemini/gemini-cli/blob/main/docs/cli/headless.md
[gquota]: https://geminicli.com/docs/resources/quota-and-pricing/
[gtos]: https://www.geminicli.com/docs/resources/tos-privacy
[g403]: https://discuss.ai.google.dev/t/urgent-mass-403-tos-bans-on-gemini-api-antigravity-for-open-source-cli-users-paid-tier/124508
[gforum]: https://discuss.ai.google.dev/t/can-a-third-party-desktop-app-run-the-official-antigravity-cli-with-the-user-s-own-google-ai-pro-ultra-subscription/190447
[infow]: https://infoworld.com/article/4255695/google-limits-antigravity-bans-to-the-coding-tool-spells-out-banned-agent-setups.html
[agy]: https://antigravity.google/docs/cli/headless.md
[agy76]: https://github.com/google-antigravity/antigravity-cli/issues/76
[gbuild]: https://docs.grok.com/build/overview.md
[gref]: https://docs.grok.com/build/cli/reference.md
[qwencode]: https://qwenlm.github.io/qwen-code-docs/en/users/features/headless
[kimi]: https://www.kimi.com/code/docs/en/kimi-code-cli/reference/kimi-command
[tpb]: https://www.thepromptbuddy.com/insights/codex-vs-claude-code-vs-gemini-cli-may-2026
[bigguy]: https://bigguyonstuff.com/best-local-llm-2026-megathread-synthesis/
[hn-local]: https://news.ycombinator.com/item?id=48542100
[hn-cc]: https://news.ycombinator.com/item?id=48989357
[hn-nerf]: https://news.ycombinator.com/item?id=49789224
[hn-cut]: https://news.ycombinator.com/item?id=50651117
[hn-guard]: https://news.ycombinator.com/item?id=48489229
[hn-susp]: https://news.ycombinator.com/item?id=48511072
[hn-glm]: https://news.ycombinator.com/item?id=48600167
[hn-dream]: https://news.ycombinator.com/item?id=50433659
[hn-cdc]: https://news.ycombinator.com/item?id=48863490
[hn-argon]: https://news.ycombinator.com/item?id=49913571
[hn-ens]: https://news.ycombinator.com/item?id=50320995
