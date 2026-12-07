import { http } from './http';

export interface HomeSummary {
  id: string;
  name: string;
  timeZone: string;
  roomCount: number;
}

export interface AiModelSummary {
  id: string;
  name: string;
  model: string;
  isDefault: boolean;
  enabled: boolean;
}

export interface ChatToolChip {
  id: string;
  name: string;
  ok?: boolean;
  message?: string;
}

export type ChatStreamEvent =
  | { type: 'delta'; text: string }
  | { type: 'reasoning' }
  | { type: 'tool_call'; toolCallId: string; toolName: string; arguments: string }
  | { type: 'tool_result'; toolCallId: string; toolName: string; ok: boolean; errorCode?: string; errorMessage?: string; durationMs: number }
  | { type: 'confirmation_required'; token: string; summary: string; expiresAt: string; toolName: string; arguments: string }
  | { type: 'verification'; verified: boolean; summary: string; mismatches: unknown[] }
  | { type: 'done'; conversationId: string; messageId: string; content: string; iterations: number }
  | { type: 'error'; code: string; message: string; retryable?: boolean };

export interface ChatStreamRequest {
  homeId: string;
  content: string;
  conversationId?: string;
  modelConfigId?: string;
}

export function getHome(): Promise<HomeSummary> {
  return http.get<HomeSummary>('/home');
}

export function listModels(): Promise<AiModelSummary[]> {
  return http.get<AiModelSummary[]>('/ai-models');
}

export async function streamChat(
  request: ChatStreamRequest,
  onEvent: (event: ChatStreamEvent) => void,
  signal: AbortSignal
): Promise<void> {
  const response = await fetch('/api/chat/messages/stream', {
    method: 'POST',
    headers: {
      'Content-Type': 'application/json',
      Accept: 'text/event-stream',
      'X-Correlation-Id': crypto.randomUUID()
    },
    body: JSON.stringify(request),
    signal
  });

  if (!response.ok) {
    const text = await response.text();
    throw new Error(text || `请求失败（HTTP ${response.status}）`);
  }

  if (!response.body) {
    throw new Error('浏览器不支持流式响应');
  }

  const reader = response.body.getReader();
  const decoder = new TextDecoder();
  let buffer = '';

  while (true) {
    const { done, value } = await reader.read();
    if (done) {
      break;
    }

    buffer += decoder.decode(value, { stream: true });

    let boundary = buffer.indexOf('\n\n');
    while (boundary >= 0) {
      const block = buffer.slice(0, boundary);
      buffer = buffer.slice(boundary + 2);

      for (const line of block.split('\n')) {
        if (!line.startsWith('data:')) {
          continue;
        }

        const payload = line.slice(5).trim();
        if (!payload) {
          continue;
        }

        onEvent(JSON.parse(payload) as ChatStreamEvent);
      }

      boundary = buffer.indexOf('\n\n');
    }
  }
}
