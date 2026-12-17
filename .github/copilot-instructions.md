# Manoir.DailyLife - Project Guidelines

## Scope

This repository hosts the `DailyLife` business domain of MaNoir: the "Today" part of the application (agenda, tasks, recurring household events).

It is allowed to contain the domain business logic, its public contracts, its API and its admin UI. It must not become the location for platform-wide transverse primitives, PlatformOps or deployment logic, or cross-domain orchestration.

## Conventions

- The pages are declared in the `today` application domain; the path prefix is `/today`.
- Page paths in the front-end are relative to the router basename (the public prefix); links must carry that prefix (see `toHref` in `main.tsx`).
- Keep `DailyLifePluginDescriptorProvider.cs`, `manoir.plugin.yaml` and the front-end routes in sync.
- Commits and pull requests are written in English; UI texts are in French.
- Use the `--mn-*` design tokens of the Kit only.
