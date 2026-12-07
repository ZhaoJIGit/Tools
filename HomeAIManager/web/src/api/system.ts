import { http } from './http';
import type { AdapterHealth, AdapterSummary, HealthResponse } from '@/types/api';

export const systemApi = {
  live(): Promise<HealthResponse> {
    return http.getRoot<HealthResponse>('/health/live');
  },

  ready(): Promise<HealthResponse> {
    return http.getRoot<HealthResponse>('/health/ready');
  },

  adapters(): Promise<AdapterSummary[]> {
    return http.get<AdapterSummary[]>('/adapters');
  },

  adapterHealth(adapterKey: string): Promise<AdapterHealth> {
    return http.get<AdapterHealth>(`/adapters/${encodeURIComponent(adapterKey)}/health`);
  }
};
