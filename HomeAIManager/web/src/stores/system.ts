import { defineStore } from 'pinia';
import { ref } from 'vue';
import { ApiError } from '@/api/http';
import { systemApi } from '@/api/system';
import type { AdapterHealth, HealthResponse } from '@/types/api';

export const useSystemStore = defineStore('system', () => {
  const live = ref<HealthResponse | null>(null);
  const ready = ref<HealthResponse | null>(null);
  const adapters = ref<AdapterHealth[]>([]);
  const loading = ref(false);
  const error = ref<string | null>(null);
  const correlationId = ref<string | null>(null);

  async function refresh(): Promise<void> {
    loading.value = true;
    error.value = null;
    correlationId.value = null;

    try {
      const [liveResult, readyResult, summaries] = await Promise.all([
        systemApi.live(),
        systemApi.ready(),
        systemApi.adapters()
      ]);

      live.value = liveResult;
      ready.value = readyResult;
      adapters.value = await Promise.all(
        summaries.map((summary) => systemApi.adapterHealth(summary.adapterKey))
      );
    } catch (cause) {
      if (cause instanceof ApiError) {
        error.value = cause.message;
        correlationId.value = cause.correlationId ?? null;
      } else {
        error.value = cause instanceof Error ? cause.message : String(cause);
      }
    } finally {
      loading.value = false;
    }
  }

  return {
    live,
    ready,
    adapters,
    loading,
    error,
    correlationId,
    refresh
  };
});
