import { http } from './http';

export interface ToolInvocationRecord {
  id: string;
  conversationId?: string | null;
  toolCallId: string;
  toolName: string;
  argumentsJson: string;
  resultJson: string;
  status: string;
  errorCode?: string | null;
  durationMs: number;
  correlationId?: string | null;
  createdAt: string;
}

export const toolInvocationsApi = {
  list: (conversationId?: string, limit = 100) => {
    const params = new URLSearchParams({ limit: String(limit) });

    if (conversationId) {
      params.set('conversationId', conversationId);
    }

    return http.get<ToolInvocationRecord[]>(`/tool-invocations?${params.toString()}`);
  }
};
