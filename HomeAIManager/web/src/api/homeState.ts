import { http } from './http';

export type OccupancyState = 'Unknown' | 'Occupied' | 'Empty';
export type HomeLockState = 'Unknown' | 'Locked' | 'Unlocked';
export type HomeGasState = 'Unknown' | 'Normal' | 'Alert';

export interface RoomSnapshot {
  id: string;
  name: string;
  occupancy: OccupancyState;
  lightsOn: number;
  lightsTotal: number;
  devicesOnline: number;
  devicesTotal: number;
  temperature?: number | null;
  humidity?: number | null;
  illuminance?: number | null;
}

export interface HomeSnapshot {
  homeId: string;
  occupancy: OccupancyState;
  isNight: boolean;
  frontDoorLock: HomeLockState;
  gas: HomeGasState;
  lightsOn: number;
  lightsTotal: number;
  devicesOnline: number;
  devicesTotal: number;
  rooms: RoomSnapshot[];
  generatedAt: string;
  fromCache: boolean;
}

export interface RoomEnvironment {
  roomId: string;
  roomName: string;
  temperature?: number | null;
  humidity?: number | null;
  illuminance?: number | null;
}

export interface EnvironmentSnapshot {
  indoorTemperature?: number | null;
  indoorHumidity?: number | null;
  outdoorTemperature?: number | null;
  illuminance?: number | null;
  rooms: RoomEnvironment[];
}

export const homeStateApi = {
  status: (homeId: string) => http.get<HomeSnapshot>(`/home/status?homeId=${homeId}`),
  environment: (homeId: string, roomId?: string) =>
    http.get<EnvironmentSnapshot>(
      `/home/environment?homeId=${homeId}${roomId ? `&roomId=${roomId}` : ''}`
    )
};
