import { http } from './http';

export interface AiModel {
  id: string;
  name: string;
  providerKey: string;
  baseUrl: string;
  model: string;
  apiKeyEnvVar?: string | null;
  hasApiKey: boolean;
  temperature?: number | null;
  maxTokens?: number | null;
  thinkingMode: string;
  reasoningEffort?: string | null;
  supportsTools: boolean;
  isDefault: boolean;
  enabled: boolean;
}

export interface AiModelInput {
  name: string;
  providerKey: string;
  baseUrl: string;
  model: string;
  apiKeyEnvVar?: string | null;
  temperature?: number | null;
  maxTokens?: number | null;
  thinkingMode: string;
  reasoningEffort?: string | null;
  supportsTools: boolean;
  enabled: boolean;
}

export const modelsApi = {
  list: () => http.get<AiModel[]>('/ai-models'),
  create: (input: AiModelInput) => http.post<AiModel>('/ai-models', input),
  update: (id: string, input: AiModelInput) => http.put<AiModel>(`/ai-models/${id}`, input),
  remove: (id: string) => http.delete<void>(`/ai-models/${id}`),
  setDefault: (id: string) => http.post<AiModel>(`/ai-models/${id}/default`)
};
