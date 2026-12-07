import { http } from './http';

export interface SceneSummary {
  id: string;
  name: string;
  description?: string | null;
  enabled: boolean;
  isBuiltIn: boolean;
}

export interface SceneActionInput {
  deviceId?: string | null;
  capability: string;
  action: string;
  parameters: Record<string, unknown>;
  stepOrder?: number;
  delayMs?: number;
  continueOnError?: boolean;
}

export interface SceneInput {
  name: string;
  description?: string | null;
  icon?: string | null;
  enabled: boolean;
  actions: SceneActionInput[];
}

export interface SceneActionDetail {
  index: number;
  deviceId?: string | null;
  capability: string;
  action: string;
  parameters: Record<string, unknown>;
  stepOrder: number;
  delayMs: number;
  continueOnError: boolean;
}

export interface SceneDetail {
  id: string;
  name: string;
  description?: string | null;
  icon?: string | null;
  enabled: boolean;
  isBuiltIn: boolean;
  actions: SceneActionDetail[];
}

export interface SceneExecutionResult {
  sceneId: string;
  status: string;
  steps: Array<{
    index: number;
    deviceId?: string | null;
    status: string;
    errorCode?: string | null;
    message?: string | null;
  }>;
  errorCode?: string | null;
  message?: string | null;
}

export const scenesApi = {
  list: (homeId: string) =>
    http.get<{ count: number; scenes: SceneSummary[] }>(`/scenes?homeId=${homeId}`),
  get: (homeId: string, sceneId: string) =>
    http.get<SceneDetail>(`/scenes/${sceneId}?homeId=${homeId}`),
  create: (homeId: string, input: SceneInput) =>
    http.post<SceneSummary>(`/scenes?homeId=${homeId}`, input),
  update: (homeId: string, sceneId: string, input: SceneInput) =>
    http.put<SceneSummary>(`/scenes/${sceneId}?homeId=${homeId}`, input),
  remove: (homeId: string, sceneId: string) =>
    http.delete<void>(`/scenes/${sceneId}?homeId=${homeId}`),
  execute: (homeId: string, sceneId: string) =>
    http.post<SceneExecutionResult>(`/scenes/${sceneId}/execute?homeId=${homeId}`)
};
