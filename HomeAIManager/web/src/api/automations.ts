import { http } from './http';

export type ConflictPolicy = 'Skip' | 'Override' | 'Queue';

export type TriggerType = 'device_state' | 'numeric' | 'time' | 'scene';

export interface TriggerDefinition {
  type: TriggerType;
  deviceId?: string | null;
  capability?: string | null;
  to?: string | null;
  from?: string | null;
  op?: string | null;
  value?: number | null;
  forSeconds?: number;
  at?: string | null;
  days?: string[] | null;
  sceneId?: string | null;
}

export interface ConditionNode {
  type: string;
  all?: ConditionNode[];
  any?: ConditionNode[];
  not?: ConditionNode;
  deviceId?: string | null;
  capability?: string | null;
  equals?: string | null;
  op?: string | null;
  value?: number | null;
  start?: string | null;
  end?: string | null;
  occupancy?: string | null;
}

export type ActionType = 'device' | 'scene' | 'delay' | 'notify';

export interface ActionDefinition {
  type: ActionType;
  deviceId?: string | null;
  capability?: string | null;
  action?: string | null;
  parameters?: Record<string, unknown>;
  sceneId?: string | null;
  seconds?: number;
  message?: string | null;
  continueOnError?: boolean;
}

export interface AutomationRule {
  id: string;
  homeId: string;
  name: string;
  enabled: boolean;
  priority: number;
  conflictPolicy: ConflictPolicy;
  trigger: TriggerDefinition;
  conditions?: ConditionNode | null;
  actions: ActionDefinition[];
  continueOnError: boolean;
  cooldownSeconds: number;
  maxRunsPerHour?: number | null;
}

export interface AutomationRuleInput {
  homeId: string;
  name: string;
  enabled: boolean;
  priority: number;
  conflictPolicy: ConflictPolicy;
  trigger: TriggerDefinition;
  conditions?: ConditionNode | null;
  actions: ActionDefinition[];
  continueOnError: boolean;
  cooldownSeconds: number;
  maxRunsPerHour?: number | null;
}

export interface AutomationRun {
  id: string;
  automationId: string;
  triggeredAt: string;
  finishedAt?: string | null;
  status: string;
  skipReason?: string | null;
  durationMs?: number | null;
  triggerSnapshotJson?: string | null;
  conditionResultJson?: string | null;
  actionResultJson?: string | null;
}

export const automationsApi = {
  list: (homeId: string) =>
    http.get<AutomationRule[]>(`/automations?homeId=${homeId}`),
  create: (input: AutomationRuleInput) =>
    http.post<AutomationRule>('/automations', input),
  update: (id: string, input: AutomationRuleInput) =>
    http.put<AutomationRule>(`/automations/${id}`, input),
  toggle: (id: string) =>
    http.post<AutomationRule>(`/automations/${id}/toggle`),
  remove: (id: string) =>
    http.delete<void>(`/automations/${id}`),
  runs: (homeId: string) =>
    http.get<AutomationRun[]>(`/automations/runs?homeId=${homeId}`)
};
