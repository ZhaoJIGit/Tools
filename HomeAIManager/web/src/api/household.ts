import { http } from './http';

export type MemberRole = 'Owner' | 'Member' | 'Guest';
export type PreferenceSource = 'Explicit' | 'Inferred';

export interface MemberSummary {
  id: string;
  displayName: string;
  role: string;
  isActive: boolean;
}

export interface MemberInput {
  displayName: string;
  role: MemberRole;
  isActive: boolean;
}

export interface PreferenceRecord {
  id: string;
  memberId?: string | null;
  key: string;
  valueJson: string;
  source: string;
  confidence?: number | null;
}

export interface PreferenceUpsertInput {
  memberId?: string | null;
  key: string;
  value: unknown;
  source: PreferenceSource;
  confidence?: number | null;
}

export interface MemoryRecord {
  id: string;
  memberId?: string | null;
  fact: string;
  tags: string[];
  confidence: number;
  sourceConversationId?: string | null;
  createdAt: string;
  lastUsedAt: string;
}

export interface MemoryInput {
  memberId?: string | null;
  fact: string;
  tags: string[];
  confidence: number;
}

export const membersApi = {
  list: (homeId: string, includeInactive = false) =>
    http.get<MemberSummary[]>(`/members?homeId=${homeId}&includeInactive=${includeInactive}`),
  create: (homeId: string, input: MemberInput) =>
    http.post<MemberSummary>(`/members?homeId=${homeId}`, input),
  update: (homeId: string, memberId: string, input: MemberInput) =>
    http.put<MemberSummary>(`/members/${memberId}?homeId=${homeId}`, input),
  deactivate: (homeId: string, memberId: string) =>
    http.delete<void>(`/members/${memberId}?homeId=${homeId}`)
};

export const preferencesApi = {
  list: (homeId: string, memberId?: string, explicitOnly = false) => {
    const params = new URLSearchParams({ homeId, explicitOnly: String(explicitOnly) });

    if (memberId) {
      params.set('memberId', memberId);
    }

    return http.get<PreferenceRecord[]>(`/preferences?${params.toString()}`);
  },
  upsert: (homeId: string, input: PreferenceUpsertInput) =>
    http.put<PreferenceRecord>(`/preferences?homeId=${homeId}`, input),
  remove: (homeId: string, key: string, memberId?: string) => {
    const params = new URLSearchParams({ homeId, key });

    if (memberId) {
      params.set('memberId', memberId);
    }

    return http.delete<void>(`/preferences?${params.toString()}`);
  }
};

export const memoryApi = {
  list: (homeId: string, memberId?: string, query?: string, limit = 20) => {
    const params = new URLSearchParams({ homeId, limit: String(limit) });

    if (memberId) {
      params.set('memberId', memberId);
    }

    if (query) {
      params.set('query', query);
    }

    return http.get<MemoryRecord[]>(`/memory?${params.toString()}`);
  },
  create: (homeId: string, input: MemoryInput) =>
    http.post<MemoryRecord>(`/memory?homeId=${homeId}`, input),
  remove: (homeId: string, memoryId: string) =>
    http.delete<void>(`/memory/${memoryId}?homeId=${homeId}`)
};
