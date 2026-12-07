export interface ProblemDetails {
  type?: string;
  title?: string;
  status?: number;
  detail?: string;
  instance?: string;
  code?: string;
  correlationId?: string;
  traceId?: string;
  errors?: Record<string, string>;
  details?: Record<string, unknown>;
}

export type AdapterHealthStatus =
  | 'Unknown'
  | 'Healthy'
  | 'Degraded'
  | 'Unavailable'
  | 'NotConfigured';

export interface AdapterHealth {
  adapterKey: string;
  status: AdapterHealthStatus;
  message?: string | null;
  checkedAt: string;
}

export interface AdapterSummary {
  adapterKey: string;
}

export interface HealthResponse {
  status: string;
  utc: string;
}
