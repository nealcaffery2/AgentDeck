# LLM leaderboards and benchmarks by task category (as of 2026-12-11)

Notes for an AgentDeck capability-ranking/router system. All leaderboard numbers below were read live from the named pages on 2026-12-11 unless another date is given. "Independent" means the leaderboard operator ran the eval itself; "vendor/self-submitted" means the score came from the model maker or a submitter. Many pages load tables dynamically, so several top-10s are partial; those spots are listed under Gaps rather than guessed.

Model families in play (Dec 2026): Anthropic (Claude Fable 5.x, Opus 5.5, Sonnet 5.5), OpenAI (GPT-6.x Astra / Sol / Terra), Google (Gemini 4 Neon / Carbon / Argon / Hydrogen), Meta (Muse Wonder / Spark), xAI (Grok 4.7). Open-weight leaders seen: Kimi K3.1 Pro (Moonshot), MiniMax-M4, Qwen4 Max / Qwen3.8-Max, DeepSeek V4.1 Flash.

## Who is #1 and top-5 in each category right now, with dates?

### Takeaway
At the top, no lab wins every category. Claude Fable 5.2 (released 2026-11-09) leads the aggregate indices (AA Intelligence Index 65, Epoch ECI 173, Vals Index 70.35%, Arena Agent Index 1,433), HLE, ARC-AGI-3 and AA-Omniscience. GPT-6.2 Astra (2026-11-17) leads ARC-AGI-2 and MathArena. Gemini 4 Carbon/Argon lead LMArena Text, MCP Atlas and lowest hallucination rate. Opus 5.5 / Fable 5.2 lead WebDev Arena. Kimi K3.1 Pro is the best open-weight model on most boards, but it trails the frontier by about 10-40 points.

### Cited Findings

**(7) General / overall**
- Artificial Analysis Intelligence Index v5.0.2, top 15 (no date on page; index regraded Nov 2026; independent): 1 Claude Fable 5.2 Max 65; 2 GPT-6.2 Astra Max 62; 3 Gemini 4 Neon Xhigh 62; 4 Gemini 4 Carbon High 60; 5 Claude Opus 5.5 Max 59; 6 GPT-6.2 Sol Max 57; 7 Claude Sonnet 5.5 Max 55; 8 Gemini 4 Hydrogen Xhigh 54; 9 GPT-6.1 Terra Max 51; 10 Gemini 4 Argon High 51; 11 Muse Wonder Full Max 50; 12 MiniMax-M4 Max 47 (open); 13 Kimi K3.1 Pro 47 (open); 14 Muse Wonder Max 44; 15 Qwen4 Max 43 — [Artificial Analysis leaderboard](https://artificialanalysis.ai/leaderboards/models)
- LMArena (now arena.ai) Text, page dated 2026-11-22, 9,241,799 total votes, crowd-sourced: 1 Gemini 4 Carbon (High) 1,527; 2 Gemini 4 Argon (High) 1,520; 3 Gemini 4 Neon (xHigh) 1,512; 4 Muse Wonder (Max) 1,512; 5 Claude Opus 5.5 (High) 1,507; 6 Claude Fable 5 (High) 1,504; 7 Claude Opus 4.6 (High) 1,503; 8 Claude Fable 5.2 (Max) 1,502; 9 Fable 5.1 (Max) 1,502; 10 Opus 4.7 (High) 1,501. Per-model CIs and vote counts were not in the fetched text — [arena.ai Text](https://arena.ai/leaderboard/text)
- Arena "Agent Arena Index" (new composite): 1 Claude Fable 5.2 Max 1,433 ($12.06/task, 26.8 min); 2 Opus 5.5 Max 1,361 ($8.08); 3 Gemini 4 Carbon High 1,312 ($2.26); 4 Gemini 4 Neon xHigh 1,310 ($2.69); 5 Sonnet 5.5 Max 1,286 ($5.03); 6 Opus 5.5 High 1,283; 7 Fable 5.1 Max 1,273; 8 GPT-6 Astra Max 1,270; 9 Gemini 4 Hydrogen xHigh 1,270 ($1.56); 10 GPT-6.1 Sol Max 1,237 ($1.10) — [arena.ai leaderboard](https://arena.ai/leaderboard)
- Epoch Capabilities Index: Claude Fable 5.2 holds the record at 173 (2026-11-09 update). Epoch says this came from pre-launch testing on its own benchmarks only and "may change" — [Epoch benchmarks](https://epoch.ai/benchmarks)
- Vals Index (updated 2026-12-10, 30 models, independent): 1 Claude Fable 5.2 70.35%; 2 Gemini 4 Neon 69.76%; 3 Claude Sonnet 5.5 69.67% — [Vals benchmarks](https://www.vals.ai/benchmarks)
- Humanity's Last Exam (Diamond), Scale Labs, no date shown: 1 Claude Fable 5.2 high 72.40±2.80; 2 GPT-6.2 Astra high 66.90±2.90; 3 Gemini 4 Neon high 65.30±2.89 — [Scale Labs leaderboard](https://labs.scale.com/leaderboard)
- ARC-AGI-2 (scored and dated by ARC Prize; per-row verification flag not shown): 1 GPT-6.2 Astra 95.8% ($29.5K, 2026-11-17); 2 GPT-6 Astra 95.0% (2026-09-02); 3 Gemini 4 Carbon 94.2% ($7.2K, 2026-11-10); 4 GPT-6.1 Sol 94.2% ($7.6K); 5 Gemini 4 Neon 93.8%; 6 Claude Fable 5.2 93.8% ($21.9K); 7 Gemini 4 Hydrogen 92.5%; 8 GPT-5.6 Sol 92.5%; 9 Yi-Chia Chen @ Fields Model 91.3% (2026-12-04, prize entry); 10 Gemini 4 Argon 91.3% ($5.8K) — [ARC Prize leaderboard](https://arcprize.org/leaderboard)
- ARC-AGI-3 Standard: 1 Claude Fable 5.2 81.2% (2026-11-09); 2 Tufa Labs 72.6% at only $12.11 (2026-12-04, Kaggle entry); 3 GPT-6.2 Astra 70.3%; 4 Gemini 4 Carbon 65.1%; 5 GPT-6 Astra 62.7%; 6 GPT-6.2 Sol 54.9%. The page also has a "provider adapter" column with higher scores, e.g. 100% for GPT-6.2 Astra. ARC-AGI-1: 11 models tied at 98.5% (saturated) — [ARC Prize leaderboard](https://arcprize.org/leaderboard)

**(2) Coding / agentic coding**
- Terminal-Bench 4.1 (tbench.ai; no verified column; entries are agent+model pairs): 1 GitHub Copilot / Copilot Fusion (max) 71.2%±2.9 (2026-11-17); 2= Claude Code / Opus 5.5 max 65.8%±3.1 (2026-09-22); 2= Claude Code / Fable 5.2 max 65.8%±2.8 (2026-11-09); 4 Antigravity CLI / Gemini 4 Carbon high 64.5%±3.2 (2026-10-28); 5 Claude Code / Sonnet 5.5 max 63.9% (2026-09-28); 6 Codex / GPT-6.2 Astra max 62.1% (2026-11-17); 7 Codex / GPT-6.2 Sol 61.5%; 8 Antigravity / Gemini 4 Neon xhigh 61.2%; 9 Codex / GPT-6.1 Sol 60.9%; 10 Codex / GPT-6 Astra 60.3%; 11 Claude Code / Kimi K3.1 Pro max 59.7%±4.2 (2026-10-24, best open-weight) — [Terminal-Bench leaderboard](https://www.tbench.ai/leaderboard)
- Vals's independent run of Terminal-Bench 4.1 (2026-12-10, 41 models) ranks it differently: 1 Claude Fable 5.2, 2 GPT-6.2 Astra, 3 Gemini 4 Carbon — [Vals benchmarks](https://www.vals.ai/benchmarks)
- SWE-Bench Pro V2 (Scale Labs): Claude Opus 5 (Claude Code) xhigh 99.40±0.40; Gemini 4 Argon (mini-swe-agent) 99.22±0.45; Claude Fable 5.1 (Claude Code) 99.10±0.50. A second set, probably the "Hard" tab, shows Opus 5 98.00, Fable 5.1 92.20, Gemini 4 Argon 92.16. Scores near 99% mean even Pro is effectively saturated — [Scale Labs leaderboard](https://labs.scale.com/leaderboard)
- SWE Atlas Overall (Scale): Claude Fable 5.2 (Claude Code) max 80.55±4.80; Opus 5.5 77.45±5.05; Fable 5.1 76.45±5.16 — [Scale Labs](https://labs.scale.com/leaderboard)
- Vals coding boards (top 3, ranks only): SWE-bench Multimodal (2026-12-02): Opus 5.5, Fable 5.2, Fable 5.1. Vibe Code Bench v1.1.1 (2026-12-08): Fable 5.2, Sonnet 5.5, Gemini 4 Neon. ProgramBench (2026-12-03): Fable 5.2, Opus 5.5, Fable 5.1. Code Migration (2026-12-02): Sonnet 5.5, Fable 5.2, Opus 5.5. IOI v2 (2026-12-08): Gemini 4 Argon, GPT-6 Astra, GPT-6.1 Sol. Vals has archived SWE-bench Verified and LiveCodeBench, with no current rankings — [Vals benchmarks](https://www.vals.ai/benchmarks)
- AA Intelligence Index coding pillar = FrontierCode-AA 2.0 (15%) + Terminal-Bench 4.1 (10%) — [AA methodology](https://artificialanalysis.ai/methodology/intelligence-benchmarking)

**(1) Agentic web browsing / research / computer use**
- Vals Web Search Index (2026-11-17, 16 configs): Parallel Fast, Parallel Advanced and Native search, all paired with Claude Opus 5.5 — [Vals benchmarks](https://www.vals.ai/benchmarks)
- Vals CUA-bench Work (2026-12-02): Opus 5.5, Gemini 4 Carbon, Gemini 4 Neon. CUA-bench Game (2026-10-13): GPT-6 Astra, Opus 5.5, Fable 5.1 — [Vals benchmarks](https://www.vals.ai/benchmarks)
- Remote Labor Index (Scale): Claude Fable 5.2 41.25; Gemini 4 Neon 23.33; Opus 5.5 21.25 — [Scale Labs](https://labs.scale.com/leaderboard)
- OSWorld: the latest numbers found are mid-2026 and conflict. One June 2026 report has Claude Mythos Preview at 85.4% and Fable 5 at 85.0% on OSWorld-Verified; another roundup has Fable 5 at 86.0%. The official OSWorld 2.0 board has not been updated since 2026-06-25 — [Epoch OSWorld-2](https://epoch.ai/benchmarks/osworld-2); [Steel leaderboard](https://leaderboard.steel.dev/leaderboards/osworld); [cryptobriefing](https://cryptobriefing.com/computer-use-agents-85-percent-osworld-benchmark/)
- BrowseComp: no December 2026 board was found. The latest claim seen is an Anthropic research preview at 86.9% (Apr 2026, vendor-reported). OpenAI's original BrowseComp paper is the methodology source — [BrowseComp paper](https://arxiv.org/html/2504.12516v1); [Steel leaderboard](https://leaderboard.steel.dev/)

**(3) Function calling / tool use**
- MCP Atlas (Scale): 1 Gemini 4 Argon 90.70±1.80; 2 Muse Spark 1.1 88.10±1.95; 3 Claude Fable 5.1 87.20±2.05 — [Scale Labs](https://labs.scale.com/leaderboard)
- BFCL V4 ("holistic agentic evaluation") was last updated 2026-04-12. Overall = unweighted average of sub-categories; FC (native) and Prompt modes are listed separately. Table rows did not load in the fetch — [BFCL](https://gorilla.cs.berkeley.edu/leaderboard.html)
- AA Index tool/agent-adjacent parts: AutomationBench-AA (5%) and AA-Briefcase (15%) — [AA methodology](https://artificialanalysis.ai/methodology/intelligence-benchmarking)

**(4) Math**
- MathArena overall "expected performance" (IRT-blended): 1 GPT-6.2 Astra (max) 86.1%±4.2 ($5.44/run, release 2026-11-17); 2 Gemini 4 Neon (high) 84.6%±7.8 (2026-11-22); 3 GPT-6.2 Sol (max) 83.4%±4.8 ($1.56). Best open model: Kimi K3.1 Pro 47.5%±4.7. Competitions covered include AIME 2026, HMMT Feb 2026, USAMO 2026, Apex and ArXivMath; IMO 2026 was not listed — [MathArena](https://matharena.ai/)
- IMO 2026 (July 2026): no official AI certification was found. In third-party runs (Deedy Das), four systems including AxiomProver scored 42/42. Cline's blind LLM-judged run had GPT-5.6 Sol at 42/42 and DeepSeek V4 Flash at 30/42, above the 29-point gold cutoff, which makes it an open-weight gold. Huawei and Xiaohongshu claimed 100% (vendor claims). For comparison, OpenAI and GDM each scored 35/42 in 2025 — [36kr](https://eu.36kr.com/en/p/3907377789719938); [Cline](https://cline.bot/blog/deepseek-wins-imo-gold-on-12-cents); [TechCrunch 2025](https://techcrunch.com/2025/07/21/openai-and-google-outdo-the-mathletes-but-not-each-other/)
- FrontierMath: Epoch's page did not show per-model scores in the fetch — [Epoch](https://epoch.ai/benchmarks)
- Vals has archived AIME, MATH 500 and ProofBench. Its Autoform-Hard board (2026-12-08) ranks GPT-6.2 Astra, Fable 5.2, GPT-6.2 Sol — [Vals](https://www.vals.ai/benchmarks)

**(5) Vision / multimodal**
- Arena Vision (page dated 2026-11-25): 1 Claude Fable 5 (High) 1,309; 2 Fable 5.2 (Max) 1,302; 3 Opus 4.7 1,299; 4 Opus 4.6 (High) 1,298; 5 Opus 4.7 (High) 1,298; 6 Qwen3.8-Max 1,295 (open family); 7 Gemini 3.7 Flash 1,294; 8 Muse Spark 1,294. Gemini 4 models do not appear, which suggests not enough votes yet. The board is tightly bunched (16 points across the top 10) — [arena.ai Vision](https://arena.ai/leaderboard/chat/vision)
- Vals archived MMMU Pro and its Multimodal Index, with no current ranking. Scale's Humanity's Sixth Sense (perception) has Gemini 4 Neon xhigh 75.86, Carbon 71.10, Hydrogen 63.35 — [Vals](https://www.vals.ai/benchmarks); [Scale Labs](https://labs.scale.com/leaderboard)

**(6) Design / UI / web generation**
- Arena WebDev (dated 2026-12-10, 1,108,548 votes): 1 Claude Opus 5.5 (Max) 1,817; 2 Fable 5.2 (xHigh) 1,815; 3 GPT-6.2 Astra (Max) 1,772; 4 Sonnet 5.5 (xHigh) 1,772; 5 GPT-6 Astra 1,765; 6 Gemini 4 Neon 1,761; 7 Gemini 4 Carbon 1,758; 8 GPT-6.2 Sol 1,753; 9 GPT-6.1 Sol 1,748; 10 Fable 5.1 1,742 — [arena.ai WebDev](https://arena.ai/leaderboard/code/webdev)
- Vals Vibe Code Bench 1-100 (2026-12-03): GPT-6.2 Astra, Gemini 4 Carbon, Gemini 4 Neon — [Vals](https://www.vals.ai/benchmarks)

**(8) Long-context**
- No current RULER, MRCR or Fiction.LiveBench standings were retrieved. The Fiction.live page returned only site navigation. Vals has archived its long-context CorpFin v2 board — [Vals](https://www.vals.ai/benchmarks)

**(9) Hallucination / factuality**
- AA-Omniscience v1.1: top Net Score is Claude Fable 5.2 Max 67 (Xhigh 65, High 64); top accuracy is Fable 5.2 Max 79%. Lowest hallucination rate: Gemini 4 Carbon (Medium) 4%, Gemini 4 Argon (High) 4%, LFM3-1.7B 8% — [AA Omniscience](https://artificialanalysis.ai/evaluations/omniscience)
- Vectara HHEM leaderboard: README last updated 2026-05-11, using HHEM-2.3 on a new, harder dataset. The 2026-04-20 snapshot top (lowest rate): o3-pro 23.3%, Phi-4-mini-instruct 23.5%, ministral-3-3b 24.2%. Rates are not comparable to the pre-2026 board, which had a 1.8% leader. The board is stale for Dec 2026 frontier models — [Vectara README](https://raw.githubusercontent.com/vectara/hallucination-leaderboard/main/README.md); [Vectara blog](https://www.vectara.com/blog/introducing-the-next-generation-of-vectaras-hallucination-leaderboard)

### Inferences
- Per-category #1 (Dec 2026): overall/reasoning is Fable 5.2. Human-preference chat is Gemini 4 Carbon. Agentic coding is Fable 5.2 / Opus 5.5 under the Claude Code harness; GitHub Copilot Fusion leads Terminal-Bench only as a multi-model harness. Web/UI is Opus 5.5 ≈ Fable 5.2. Tool use (MCP Atlas) is Gemini 4 Argon. Math is GPT-6.2 Astra. ARC-AGI-2 is GPT-6.2 Astra; ARC-AGI-3 is Fable 5.2. Vision preference is Claude Fable 5 / 5.2, though stale. Factuality: Fable 5.2 leads net score and Gemini 4 Carbon/Argon have the fewest hallucinations.
- Opus 5.5 and Gemini 4 Carbon/Hydrogen are the cost-efficient picks: Agent Arena Index 1,283-1,312 at $1.5-2.5/task versus Fable 5.2 at $12/task.
- Open-weight models (Kimi K3.1 Pro, MiniMax-M4, Qwen4/3.8) sit about 15-20 AA points behind and about 40 points behind on MathArena. On Terminal-Bench, Kimi K3.1 Pro (59.7%) is about 6 points behind the best single model.

### Gaps
- BFCL V4, tau2-bench and MCPMark/MCP-Universe top-10 rows did not load. BFCL itself was last refreshed 2026-04-12.
- No December 2026 BrowseComp, GAIA, WebArena, Mind2Web or OSWorld 2.0 board was found. Official OSWorld 2.0 was frozen on 2026-06-25.
- SWE-bench Verified table (swebench.com) content was truncated. LiveCodeBench and Aider Polyglot were not retrieved; Vals archives LCB.
- FrontierMath tier 1-3 and tier 4 scores, HMMT and AIME per-competition scores, and MMMU and video-understanding scores were not retrieved.
- RULER, MRCR and Fiction.LiveBench had no current data. SimpleQA was not retrieved.
- Design Arena (designarena.ai) was not fetched.
- Arena per-model CIs and vote counts were not in the page text.

## Which benchmarks are most predictive of real agent performance and which are gamed/saturated?

### Takeaway
The saturated benchmarks are ARC-AGI-1, SWE-bench Verified (flawed and contaminated), and SWE-Bench Pro V2 (99%+). AIME, MATH-500, GPQA, MMLU-Pro and MMMU-Pro have been archived by Vals. The most predictive signals are fresh, harness-run agentic evals reported with CIs: Terminal-Bench 4.1, ARC-AGI-3, Remote Labor Index, SWE Atlas, and Arena's Agent/WebDev boards (real users). Their scores depend heavily on the harness/scaffold and on spend.

### Cited Findings
- OpenAI stopped reporting SWE-bench Verified (2026-02-23), calling it "increasingly contaminated," and recommends SWE-bench Pro. Of 138 problems o3 repeatedly failed, at least 59.4% had flawed tests that rejected correct fixes. Scores moved only from 74.9% to 80.9% over six months — [OpenAI](https://openai.com/index/why-we-no-longer-evaluate-swe-bench-verified/); [The Decoder](https://the-decoder.com/openai-wants-to-retire-the-ai-coding-benchmark-that-everyone-has-been-competing-on/)
- Epoch's benchmark review (2026-09-03) labels SWE-bench Verified "Flawed" and notes that all tasks and solutions are public — [Epoch review](https://epoch.ai/benchmarks/swe-bench-verified/review)
- The "SWE-Bench Illusion" paper argues that models memorize rather than reason on SWE-bench — [arXiv 2506.12286](https://arxiv.org/html/2506.12286v4)
- SWE-Bench Pro V2 top-3 are all ≥99.1% — [Scale Labs](https://labs.scale.com/leaderboard)
- ARC-AGI-1: 11 models tied at 98.5%. ARC-AGI-2 top 10 are all ≥91.3%. ARC-AGI-3 still spreads from 81% to 24%. Costs reach $29.5K for GPT-6.2 Astra, while Tufa Labs scored 72.6% for $12, so frontier scores are partly compute purchases — [ARC Prize](https://arcprize.org/leaderboard)
- The ARC "provider adapter" column shows GPT-6.2 Astra at 100% versus 70.3% standard, a clear case of scaffold dependence — [ARC Prize](https://arcprize.org/leaderboard)
- Terminal-Bench ranks agent+model pairs. Copilot Fusion (a multi-model harness) is #1 at 71.2%. The same models rank differently on Vals's own re-run (Fable 5.2 > GPT-6.2 Astra > Gemini 4 Carbon) — [tbench](https://www.tbench.ai/leaderboard); [Vals](https://www.vals.ai/benchmarks)
- Vals has archived SWE-bench Verified, LiveCodeBench, AIME, MMMU Pro, GPQA Diamond, MMLU Pro, MATH 500 and MGSM — [Vals](https://www.vals.ai/benchmarks)
- Example of vendor-vs-independent discrepancy: Epoch measured Claude 3.5 Sonnet at 0.55±0.03 on GPQA Diamond (16 runs) versus Anthropic's claimed 65% — [Epoch](https://epoch.ai/benchmarks)
- Epoch's ECI record for Fable 5.2 rests on pre-launch, Epoch-only benchmarks and is flagged as provisional — [Epoch](https://epoch.ai/benchmarks)
- MathArena says it uses problems released after training cut-offs, but its "expected performance" partly imputes missing results via IRT — [MathArena](https://matharena.ai/)
- IMO 2026 results are third-party, LLM-judged or vendor claims, with no official certification — [Cline](https://cline.bot/blog/deepseek-wins-imo-gold-on-12-cents); [36kr](https://eu.36kr.com/en/p/3907377789719938)
- AA dropped GDPval-AA from Index v5.0. AA-Omniscience v1.1 halved the question set and is not comparable to v1. Version churn breaks time series — [AA methodology](https://artificialanalysis.ai/methodology/intelligence-benchmarking)
- Arena Text is crowd preference: the top 15 span only 34 Elo, and older Opus 4.6 (1,503) is within noise of Fable 5.2 (1,502). Vision Arena lacks Gemini 4 entries — [arena.ai Text](https://arena.ai/leaderboard/text); [arena.ai Vision](https://arena.ai/leaderboard/chat/vision)
- The Vectara board shifted to a new dataset in 2026 (leader's rate jumped from 1.8% to 23.3%) and was last updated in May 2026 — [Vectara README](https://raw.githubusercontent.com/vectara/hallucination-leaderboard/main/README.md)

### Inferences
- Router weighting: treat ARC-AGI-1, SWE-bench Verified, SWE-Bench Pro V2, AIME/MATH, GPQA and MMLU-Pro as no signal at the frontier (ceiling or contaminated), keeping at most a floor check for small/open models. Weight Terminal-Bench 4.1, ARC-AGI-3, RLI, SWE Atlas, the Arena Agent Index and AA-Omniscience highest for agent work.
- Always key a score on (model, effort level, harness). The same model differs by more than 5 points across harnesses (Terminal-Bench vs Vals) and by about 30 points on ARC-AGI-3 with a provider adapter.
- Prefer independently run sources (AA, Vals, Epoch, ARC Prize, Scale, MathArena) over vendor launch posts. Down-weight single-run or pre-launch results.
- Arena Elo is good for chat and UI preference, but deltas under about 15 Elo are noise.

### Gaps
- Correlations between each benchmark and real deployed agent success were not found. The agent-relevant claims above are inference, not measured predictive validity.
- No 2026 contamination audits were found for Terminal-Bench, BFCL or tau2.

## What normalized scoring approach do respected aggregators use, and how could an agent router combine these into per-category scores with uncertainty?

### Takeaway
AA uses a fixed-weight average of pass@1 scores (4 pillars at 25% each), clamping Elo-type inputs to 0-1. Epoch's ECI moved to a Bayesian latent-ability model (2026-11-04) with uncertainty. Arena uses Bradley-Terry Elo with bootstrap CIs. MathArena uses IRT to impute missing results. A router can copy this: normalize each benchmark, fit a per-category latent-ability model that handles missing data, and carry the posterior SD forward as uncertainty.

### Cited Findings
- AA Intelligence Index v5.0.2 has four pillars at 25% each. Knowledge Work: AA-Briefcase v1.1 15%, AutomationBench-AA 5%, GDP.pdf 5%. Coding: FrontierCode-AA 2.0 15%, Terminal-Bench 4.1 10%. Science: Terminal-Bench-Science 0.1 15%, CritPt v2 10%. General: AA-Omniscience v1.1 15% (10% accuracy + 5% non-hallucination), HLE-Diamond 10% — [AA methodology](https://artificialanalysis.ai/methodology/intelligence-benchmarking)
- AA normalizes Elo inputs as clamp((Elo−500)/2000), anchored to GPT-5.5 (medium) = 1000, with the Elo frozen when a model is added. Evals are pass@1 averaged over repeats (Terminal-Bench 3, CritPt 5, GDP.pdf 5, others 1). AA publishes no CI for the Index itself — [AA methodology](https://artificialanalysis.ai/methodology/intelligence-benchmarking)
- AA-Omniscience Net Score: +1 per correct answer, −1 per hallucination, 0 for abstaining. It uses 3,000 questions over 42 topics and an LLM answer-matcher — [AA methodology](https://artificialanalysis.ai/methodology/intelligence-benchmarking)
- Epoch ECI combines many benchmarks into one capability scale. On 2026-11-04 it moved to "a Bayesian model" for better uncertainty estimates and direct model comparisons. Whether this is IRT was not confirmed in the text — [Epoch](https://epoch.ai/benchmarks)
- MathArena's "expected performance" blends observed scores with IRT-estimated scores for missing competitions and reports ±CI and cost per run — [MathArena](https://matharena.ai/)
- Arena reports a "Confidence Intervals on Arena Score" plot and new composite indices (Agent, Work, Coding, Alignment) with $/task and time/task — [arena.ai](https://arena.ai/leaderboard)
- BFCL Overall is an unweighted mean of sub-categories — [BFCL](https://gorilla.cs.berkeley.edu/leaderboard.html)
- Scale reports ± intervals per score. Terminal-Bench reports ±CI per entry — [Scale Labs](https://labs.scale.com/leaderboard); [tbench](https://www.tbench.ai/leaderboard)

### Inferences
Proposed router scoring:
1. Ingest a tuple (model, effort, harness, benchmark, version, score, CI or n, date, source_type ∈ {independent, vendor}).
2. Normalize each benchmark to 0-1. Accuracy-style scores are used as-is, rescaled against a chance floor and a "saturation ceiling." Elo scores use AA's clamp((Elo−500)/2000) or a logistic win-probability against a fixed anchor model.
3. For each of the 9 categories, fit a latent-ability model (2-parameter IRT or Bayesian hierarchical, as in Epoch ECI and MathArena) with benchmark difficulty and discrimination. This handles missing cells and down-weights saturated benchmarks automatically, because their discrimination goes to 0.
4. Measurement variance = reported CI², or p(1−p)/n when only n is known. Inflate it ×2-4 for vendor-reported, single-run or pre-launch results. Add a time-decay term (e.g. half-life ≈ 90 days) and a harness-mismatch penalty when the router's own harness differs from the eval's.
5. Output per category: posterior mean ± SD. Route with Thompson sampling or an upper-confidence-bound rule that is cost-aware: score − λ·($/task), using AA/Arena $/task.
6. Calibrate the priors with AgentDeck's own task outcomes (online Bradley-Terry over pairwise "which model's run succeeded") so public benchmarks act as priors, not ground truth.

### Gaps
- Exact Epoch ECI formulation (IRT parameters, priors) and Arena's CI method for the composite indices were not retrieved.
- AA does not publish a per-category Index CI. The router would have to derive variance itself.
