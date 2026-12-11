# ADR 0002: Learned routing changes only through a held-out gate

Date: 2026-12-11. Status: accepted.

## Context

Requirement A13: a verified trace changes candidate ranking, and a rejected regression can never replace the active policy. Before this change the track record (`RouteStats`) scored every executor with fixed constants (prior 2, 30-day window). Nothing was learned about how to read the record, and nothing could be rolled back.

## Decision

- The learned part of routing is a `RoutePolicy`: the prior (how many results before a score moves far from 0.5) and the look-back window in days.
- At start, `PolicyGate.Evaluate` fits a candidate from a small grid (prior 1, 2, 4, 8; window 7, 14, 30, 60 days) on the older three quarters of the record, then scores the candidate and the active policy on the newest quarter, which the fit never saw. Metric: mean squared error of the score each policy would have given before each result.
- The candidate is promoted only when at least 20 held-out results exist and its error is lower by more than 0.002. Otherwise the active policy stays.
- Each decision other than "nothing to do" is appended to the `route-policy-gate` journal. A promotion saves the old policy as `route-policy-previous`; `/routing policy rollback` swaps them back.
- The policy cannot touch hard limits (`CapabilityRouter.Exclusion`), local-only, paused providers or saved user preferences (`RoutingPreferences`). Those are separate inputs that learning never writes.

## Consequences

- Ranking still moves online with every result (that is the record itself); only the way it is read is gated.
- Results are counted as `Completed` or a failure the executor is blamed for, the same filter `RouteStats.Count` already used. Counting only `Verified` results was considered and deferred: plain text answers are never verified, so it would starve every text route of history. Listed in remaining work.
- Rollback holds until the next start, when the gate may promote again only if newer results still favor the candidate.
