# DepotLink project guidance

## Repository role and workflow

- This Git repository is the canonical source. Treat the `origin` remote's `main`
  branch as the last accepted and playable state.
- Do development on short-lived, issue-focused branches from `main`. Merge only
  reviewed and verified changes; do not use the live game installation as a source
  checkout.
- The live KSP `GameData` tree is a deployment and runtime-test target only. Preserve
  unrelated installed mods, configuration, saves, and user changes.
- Repository-local builds and package staging belong under `artifacts/`. Deployment
  must remain an explicit action and must refuse to replace files while KSP is running.
- DepotLink core and DepotLinkKerbalism share this source repository but remain two
  installable packages. Core must work without Kerbalism; the companion may depend on
  both DepotLink and Kerbalism and must not copy either dependency into its package.

## Portability and privacy

- Never commit machine-specific absolute paths, usernames, Steam-library locations,
  editor workspaces, Codex directories, or assumptions about one developer's machine.
  This applies to source, project files, scripts, tests, documentation, examples, and
  committed build metadata.
- Resolve external locations through command parameters, environment variables, or
  MSBuild properties. Use relative paths or placeholders such as `<KSP_ROOT>` in
  documentation. If a required location is missing, fail with an actionable message;
  do not silently probe or default to a personal installation.
- Build scripts must continue to support `-KspRoot` / `DEPOTLINK_KSP_ROOT` and
  `-MSBuildPath` / `DEPOTLINK_MSBUILD_PATH`. Direct MSBuild callers may supply
  `KspManagedDir` and explicit dependency DLL properties without `KspRoot`.
- A developer's local VS Code workspace may contain local paths only when it remains
  outside this repository and is not committed.
- Do not commit private review output, prompts, agent/session traces, credentials,
  saves, logs, caches, crash dumps, generated binaries, or copied KSP/third-party DLLs.
- Never edit or redistribute Squad models or textures. The terminal part may reference
  a stock model path from configuration.

## Implementation discipline

- Make the smallest change that solves the observed problem. Preserve unrelated work
  and do not refactor adjacent code without a concrete need.
- Do not change gameplay semantics from `docs/architecture/approved-design.md` without
  user review. Update `docs/issues.md` when an issue's scope or validation state changes.
- Prefer deterministic, pure transaction logic with KSP object access at the boundary.
  Resource conservation, throughput enforcement, save compatibility, and idempotent
  loaded/unloaded behavior are release gates.
- Keep Kerbalism-specific scheduling inside the optional companion. Core may expose
  generic settlement contracts but must not acquire a hard Kerbalism assembly reference.
- Treat KSP and Kerbalism dependencies as non-copying build references. Do not add
  dependency DLLs, generated `bin`/`obj`, or package output to Git.

## Verification

- Run `git diff --check` and review the focused diff before committing.
- For core changes, run Debug and Release builds with tests through
  `scripts/build.ps1`, then run `scripts/verify-package.ps1`.
- For companion changes, also run the Release companion build/tests through
  `scripts/build-kerbalism-probe.ps1` and `scripts/verify-kerbalism-probe.ps1`.
- When changing build discovery, verify direct MSBuild builds using explicit managed
  and dependency paths without setting `KspRoot`.
- Audit tracked files for personal absolute paths, private review artifacts, secrets,
  and generated dependencies before publishing.
- Validate source and compiled output before requesting a KSP restart. Runtime claims
  require a fresh `KSP.log`, focused reproduction steps, and save/cache evidence when
  relevant; a successful compile alone is not runtime verification.

## Git and release hygiene

- Keep commits issue-focused, stage only intended files, and do not add co-author
  trailers. Preserve unrelated dirty changes.
- Keep `main` buildable and playable. Use the public branch/PR history for ongoing work;
  keep private reviews and machine-local notes outside Git.
- Do not create public releases, tags, CKAN metadata, or upload packages without an
  explicit release decision. A release also requires an approved license and separate
  package metadata for DepotLink and DepotLinkKerbalism.
