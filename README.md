# Manoir.DailyLife

The main "smart life" part of MaNoir: what matters today for the household.

It is the root of the "Aujourd'hui" application domain. Today it only ships the home page (`/today`), with the day's agenda, tasks and recurring household events to come.

## Role in the platform

- Installed at the minimum setup, like the Platform: Gaia deploys it as a required module.
- `/` on the server leads to this module's home page (`/today/home`).
- Declares its pages in the `today` application domain, so they appear under "Aujourd'hui" in the header bar of every MaNoir front-end.

## Repository layout

- `packages/MaNoir.DailyLife/`: domain logic and the plugin descriptor (`DailyLifePluginDescriptorProvider`).
- `apps/MaNoir.DailyLife.AdminUi/`: the .NET web host (published descriptor, static front-end).
- `ui/MaNoir.DailyLife.AdminUi.Front/`: the React front-end, built on `@manoir-app/core-admin-ui-kit`.
- `tests/MaNoir.DailyLife.UnitTests/`: unit tests.
- `deploy/docker-compose.yml` and `manoir.plugin.yaml`: what Gaia deploys (path prefix `/today`).

## Keeping the registration in sync

Three pieces are kept in sync by hand (a unit test checks the main ones):

1. `DailyLifePluginDescriptorProvider.cs`: the real source of the admin navigation, published at startup.
2. `manoir.plugin.yaml`: feeds the plugin catalog and the deployment (`deployment.adminUi.pathPrefix`).
3. `ui/.../src/main.tsx`: the front-end routes (paths are relative to the path prefix).

## Branches

Work goes through `dev` (image `:dev`), then `dev` to `main` (image `:latest` and catalog publication).
