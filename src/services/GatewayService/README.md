# Charisma Gateway Service

This is the API Gateway for Charisma, built with .NET 8 and Ocelot. It provides routing, JWT authentication, rate limiting, and endpoint aggregation for all backend services.

## Features
- Ocelot-based API Gateway
- JWT validation (via IdentityService)
- Rate limiting per route
- Centralized logging (Serilog)
- Easy route config via `ocelot.json`

## Usage
- Configure downstream services in `ocelot.json`
- Set JWT authority/audience in `appsettings.json`
- Build and run with Docker or .NET CLI

## Extending
Add new routes in `ocelot.json` for each backend service. Integrate NGINX for edge proxying and WAF as needed.
