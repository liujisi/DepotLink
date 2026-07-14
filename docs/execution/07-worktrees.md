# Worktree and parallel ownership plan

## Why no feature worktrees exist yet

All feature lanes depend on names, schemas, DTOs, build inclusion, and test seams that do not exist until the foundation commit. Creating worktrees earlier would invite incompatible versions of the same central files.

The planning repository is the current pause point. When implementation resumes:

1. Create and complete `foundation/contracts` sequentially.
2. Merge it to `main` after review.
3. Record the exact foundation commit.
4. Create feature worktrees from that commit.

## Planned worktrees

```powershell
git worktree add ..\DepotLink-core -b feature/transaction-engine
git worktree add ..\DepotLink-ui -b feature/management-ui
git worktree add ..\DepotLink-content -b feature/terminal-content
```

Create `chore/packaging` as a fourth worktree only if there is a real concurrent owner; otherwise keep packaging skeleton work in the primary integration checkout.

## Ownership matrix

| Lane | Owned paths | Must not edit |
|---|---|---|
| Foundation/integration | solution/build, `Api/**`, shared domain/persistence/config, composition, deploy | Feature-owned UI/content files except merge resolution |
| Transaction | `Transactions/**`, `Resources/**`, core tests | Scenario schema, UI, part/package files |
| UI | `UI/**`, toolbar icon/source, `en-us_ui.cfg`, UI tests | Resource mutation, persistence schema, part balance |
| Content | part configs/assets, ReStock compatibility, `en-us_parts.cfg`, content tests | Plugin contracts, UI, deploy logic |
| Packaging | staging/version/readme/license/notices/changelog | Runtime semantics and live deployment |

Shared-contract change procedure:

1. Stop affected lanes.
2. Integration owner makes one dedicated contract commit.
3. Review it centrally.
4. Merge/cherry-pick it into every active worktree.
5. Resume only after all branches compile against the same contract.

## Shared live-install rule

Parallel worktrees build only to their own repository-local artifacts. They never copy a DLL or config into the common KSP installation. The primary integration checkout is the sole deployment owner and verifies that KSP is closed before replacing the DLL.

## Branch completion

Every feature branch must have:

- Branch-specific tests and acceptance criteria passing.
- Focused diff and `git diff --check` clean.
- No ownership violations or unrelated files.
- Issue-focused commit and clean worktree.
- Handoff describing exact files, tests, limitations, and integration needs.

After merge and verification, remove completed worktrees and delete merged feature branches with normal non-destructive Git commands.
