import { onUnmounted, ref } from 'vue';

export interface DeviceStatePayload {
  deviceId: string;
  online: boolean;
  values: Record<string, unknown>;
  updatedAt?: string;
}

export function useEventStream(handlers: {
  onDeviceState?: (payload: DeviceStatePayload) => void;
}) {
  const connected = ref(false);
  let socket: WebSocket | null = null;
  let reconnectTimer: number | undefined;
  let closed = false;

  function connect(): void {
    const scheme = window.location.protocol === 'https:' ? 'wss' : 'ws';
    socket = new WebSocket(`${scheme}://${window.location.host}/ws/events`);

    socket.onopen = () => {
      connected.value = true;
      socket?.send(
        JSON.stringify({
          type: 'subscribe',
          topics: ['device.state']
        })
      );
    };

    socket.onmessage = (event) => {
      try {
        const message = JSON.parse(event.data) as {
          type: string;
          payload?: DeviceStatePayload;
        };

        if (message.type === 'device.state' && message.payload) {
          handlers.onDeviceState?.(message.payload);
        }
      } catch {
        // 忽略非 JSON 消息
      }
    };

    socket.onclose = () => {
      connected.value = false;
      if (!closed) {
        reconnectTimer = window.setTimeout(connect, 3000);
      }
    };
  }

  connect();

  onUnmounted(() => {
    closed = true;
    window.clearTimeout(reconnectTimer);
    socket?.close();
  });

  return { connected };
}
