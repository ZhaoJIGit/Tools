import { http } from './http';

export type SuggestionSeverity = 'Info' | 'Warning' | 'Critical';

export interface Suggestion {
  id: string;
  severity: SuggestionSeverity;
  category: string;
  title: string;
  reason: string;
  evidence: string[];
  action: string;
}

export const suggestionsApi = {
  list: (homeId: string) => http.get<Suggestion[]>(`/suggestions?homeId=${homeId}`),
  dismiss: (homeId: string, suggestionId: string) =>
    http.post<void>(`/suggestions/${suggestionId}/dismiss?homeId=${homeId}`)
};
