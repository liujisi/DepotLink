# DepotLink project guidance

## Current phase gate

Wave 1 parallel implementation is active. Follow the lane-specific plans in
`docs/execution/02-transaction-engine.md`, `04-management-ui.md`, and
`05-terminal-content-packaging.md`, including their path ownership and stop criteria.

Shared foundation contracts are frozen. Runtime/Kerbalism integration remains blocked
until the transaction engine and terminal codec have passed their lane reviews.

## Boundaries

- Treat the repository root as the source checkout.
- The live KSP installation is a deployment target, not a source tree.
- Build into repository-local `artifacts/`; only the integration checkout may deploy to live `GameData/DepotLink`.
- Never edit or redistribute Squad models or textures. The prototype part may reference a stock model path.
- Kerbalism support is optional and must not become a hard assembly dependency.
- Preserve unrelated changes in the live GameData repository.

## Implementation discipline

- Keep each branch within the file ownership defined by `docs/execution/07-worktrees.md`.
- Do not change gameplay semantics from `docs/architecture/approved-design.md` without user review.
- Prefer deterministic, pure transaction logic with KSP object access at the boundary.
- Resource conservation, throughput enforcement, and save compatibility are release gates.
- Validate source and compiled output before requesting a KSP restart.
- Runtime claims require a fresh `KSP.log`, save/cache evidence where relevant, and focused reproduction steps.
- Keep commits issue-focused and do not add co-author trailers.
