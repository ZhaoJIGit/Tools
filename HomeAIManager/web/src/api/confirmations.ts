import { http } from './http';

export interface ConfirmationExecution {
  status: string;
  ok?: boolean | null;
  errorCode?: string | null;
  errorMessage?: string | null;
  result?: unknown;
}

export const confirmationsApi = {
  confirm: (token: string) =>
    http.post<ConfirmationExecution>(`/confirmations/${token}/confirm`),
  reject: (token: string) =>
    http.post<ConfirmationExecution>(`/confirmations/${token}/reject`)
};
