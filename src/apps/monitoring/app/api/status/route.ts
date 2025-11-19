const DEFAULT_SERVICES = [
  {
    name: "IdentityService",
    url: process.env.MONITORING_IDENTITY_URL ?? "http://localhost:5000",
    path: "/swagger/v1/swagger.json",
    description: "OIDC / OpenIddict authority"
  },
  {
    name: "MemberService",
    url: process.env.MONITORING_MEMBER_URL ?? "http://localhost:5010",
    path: "/swagger/v1/swagger.json",
    description: "Member lifecycle + campaign awards"
  },
  {
    name: "RewardsService",
    url: process.env.MONITORING_REWARDS_URL ?? "http://localhost:5055",
    path: "/swagger/v1/swagger.json",
    description: "Catalog + reservations"
  },
  {
    name: "TokenLedgerService",
    url: process.env.MONITORING_LEDGER_URL ?? "http://localhost:5088",
    path: "/swagger/v1/swagger.json",
    description: "Double-entry ledger"
  },
  {
    name: "SagaHostService",
    url: process.env.MONITORING_SAGA_URL ?? "http://localhost:5075",
    path: "/health/live",
    description: "RedeemRewardSaga orchestrator"
  },
  {
    name: "Grafana",
    url: process.env.MONITORING_GRAFANA_URL ?? "http://localhost:3000",
    path: "/",
    description: "Dashboards"
  },
  {
    name: "Jaeger",
    url: process.env.MONITORING_JAEGER_URL ?? "http://localhost:16686",
    path: "/",
    description: "Traces"
  }
];

export async function GET() {
  const checks = await Promise.all(
    DEFAULT_SERVICES.map(async (service) => {
      const start = performance.now();
      try {
        const response = await fetch(`${service.url}${service.path}`, {
          cache: "no-store",
          next: { revalidate: 0 }
        });
        const latency = performance.now() - start;
        const status = response.ok ? "healthy" : "degraded";
        return {
          ...service,
          status,
          latency: Number(latency.toFixed(0)),
          code: response.status
        };
      } catch (error) {
        return {
          ...service,
          status: "down",
          latency: null,
          code: null,
          error: (error as Error).message
        };
      }
    })
  );

  return Response.json({
    generatedAt: new Date().toISOString(),
    services: checks
  });
}

