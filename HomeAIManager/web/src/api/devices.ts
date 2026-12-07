import { http } from './http';

export interface DeviceListItem {
  id: string;
  name: string;
  deviceType: string;
  roomId: string | null;
  online: boolean;
  capabilities: string[];
  values: Record<string, unknown>;
  adapterKey?: string;
  externalId?: string;
}

export interface DeviceListResponse {
  count: number;
  devices: DeviceListItem[];
}

export interface DeviceCommandResponse {
  status: string;
  deviceId: string;
  capability: string;
  action: string;
  errorCode?: string | null;
  errorMessage?: string | null;
  observedValues?: Record<string, unknown> | null;
  isSuccess: boolean;
}

export function listDevices(
  homeId: string,
  filters: { deviceType?: string; onlineOnly?: boolean; limit?: number } = {}
): Promise<DeviceListResponse> {
  const params = new URLSearchParams({
    homeId,
    limit: String(filters.limit ?? 50),
    onlineOnly: String(filters.onlineOnly ?? false)
  });

  if (filters.deviceType) {
    params.set('deviceType', filters.deviceType);
  }

  return http.get<DeviceListResponse>(`/devices?${params.toString()}`);
}

export function sendCommand(
  deviceId: string,
  capability: string,
  action: string,
  parameters: Record<string, unknown> = {}
): Promise<DeviceCommandResponse> {
  return http.post<DeviceCommandResponse>(`/devices/${deviceId}/commands`, {
    capability,
    action,
    parameters
  });
}
