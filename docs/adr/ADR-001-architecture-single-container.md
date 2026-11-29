# ADR-001: .NET 10 Minimal API + React 19/TS SPA in One Container

- **Status**: Accepted
- **Date**: 2026-11-29

## Context

Inkarr is a self-hosted, mobile-first eBook request manager inspired by [Spokarr](https://github.com/BlugDeg/Spokarr). Users browse covers, search, and approve requests from phones and desktops, while admins deploy it as a single lightweight container on a homelab server, NAS, or Unraid box.

## Decision

Build the backend in **.NET 10 (ASP.NET Core Minimal APIs)** with strict one-way vertical-slice layering (`Inkarr.Domain` → `Inkarr.Infrastructure` → `Inkarr.Features` → `Inkarr.Api`) and the frontend as a **React 19 + TypeScript (Vite) PWA** typed directly from the build-time OpenAPI specification via `openapi-fetch` and TanStack Query.

Package both into **one Docker container**: the Vite build outputs static assets into `wwwroot/`, served by `Inkarr.Api` alongside `/api/*` and background `BackgroundService` loops.

## Consequences

- Single container deployment with no SignalR circuit drops on sleeping mobile devices (unlike Blazor Server) and no heavy WebAssembly cold start (unlike Blazor WASM).
- Strict compile-time boundaries keep `Inkarr.Domain` pure and `Inkarr.Features` host-neutral.
- Frontend and backend share one contract via build-time OpenAPI generation.
