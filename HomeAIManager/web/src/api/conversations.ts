import { http } from './http';
import type { ToolInvocationRecord } from './toolInvocations';

export interface Conversation {
  id: string;
  homeId: string;
  title: string;
  modelConfigId?: string | null;
  messageCount: number;
  summary?: string | null;
  createdAt: string;
  updatedAt: string;
}

export interface ConversationMessage {
  id: string;
  seq: number;
  role: string;
  content: string;
  toolCalls?: Array<{ id: string; name: string; argumentsJson: string }> | null;
  toolCallId?: string | null;
  createdAt: string;
}

export interface TimelineMessage {
  id: string;
  seq: number;
  role: string;
  content: string;
  reasoningContent?: string | null;
  toolCalls?: Array<{ id: string; name: string; argumentsJson: string }> | null;
  toolCallId?: string | null;
  modelName?: string | null;
  createdAt: string;
}

export interface DecisionTimelineSummary {
  toolCalls: number;
  failures: number;
  totalDurationMs: number;
}

export interface ConversationTimeline {
  conversation: {
    id: string;
    title: string;
    modelConfigId?: string | null;
    modelName?: string | null;
    messageCount: number;
    hasSummary: boolean;
    createdAt: string;
    updatedAt: string;
  };
  context: {
    historyMessages: number;
    summaryIncluded: boolean;
    modelName?: string | null;
  };
  messages: TimelineMessage[];
  invocations: ToolInvocationRecord[];
  summary: DecisionTimelineSummary;
}

export const conversationsApi = {
  list: (homeId: string) =>
    http.get<Conversation[]>(`/chat/conversations?homeId=${homeId}`),
  messages: (id: string) =>
    http.get<ConversationMessage[]>(`/chat/conversations/${id}/messages`),
  timeline: (id: string) =>
    http.get<ConversationTimeline>(`/conversations/${id}/timeline`),
  remove: (id: string) => http.delete<void>(`/chat/conversations/${id}`)
};
