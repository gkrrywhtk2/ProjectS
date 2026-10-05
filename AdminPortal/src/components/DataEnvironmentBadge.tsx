import type { AdminEnvironment } from "../app/AdminEnvironmentContext";

export function dataEnvironmentName(environment: AdminEnvironment): string {
  return environment === "live" ? "라이브 서버" : "개발 서버";
}

export function DataEnvironmentBadge({ environment }: { environment: AdminEnvironment }) {
  return <span className={`data-environment-badge ${environment}`}>
    데이터 서버: {dataEnvironmentName(environment)} ({environment.toUpperCase()})
  </span>;
}
