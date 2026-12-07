import { afterEach, describe, expect, it, vi } from 'vitest';
import { ApiError, http } from './http';

function jsonResponse(body: unknown, status = 200, contentType = 'application/json'): Response {
  return new Response(JSON.stringify(body), {
    status,
    headers: { 'Content-Type': contentType }
  });
}

describe('http', () => {
  afterEach(() => {
    vi.unstubAllGlobals();
  });

  it('returns parsed json on success', async () => {
    const fetchMock = vi.fn().mockResolvedValue(jsonResponse({ status: 'ok' }));
    vi.stubGlobal('fetch', fetchMock);

    const result = await http.get<{ status: string }>('/system');

    expect(result.status).toBe('ok');
    const [url, init] = fetchMock.mock.calls[0] as [string, RequestInit];
    expect(url).toBe('/api/system');
    expect((init.headers as Headers).get('X-Correlation-Id')).toBeTruthy();
  });

  it('throws ApiError with problem details on failure', async () => {
    const fetchMock = vi.fn().mockResolvedValue(
      jsonResponse(
        {
          code: 'device.not_found',
          detail: '设备不存在',
          correlationId: 'corr-1',
          status: 404
        },
        404,
        'application/problem+json'
      )
    );
    vi.stubGlobal('fetch', fetchMock);

    await expect(http.get('/devices/unknown')).rejects.toMatchObject({
      status: 404,
      code: 'device.not_found',
      correlationId: 'corr-1',
      message: '设备不存在'
    });

    const error = await http.get('/devices/unknown').catch((cause: unknown) => cause);
    expect(error).toBeInstanceOf(ApiError);
  });

  it('falls back to status text when error body is not json', async () => {
    const fetchMock = vi.fn().mockResolvedValue(
      new Response('oops', {
        status: 502,
        statusText: 'Bad Gateway',
        headers: { 'Content-Type': 'text/plain' }
      })
    );
    vi.stubGlobal('fetch', fetchMock);

    await expect(http.get('/broken')).rejects.toMatchObject({
      status: 502,
      message: 'Bad Gateway'
    });
  });

  it('supports root endpoints without /api prefix', async () => {
    const fetchMock = vi.fn().mockResolvedValue(jsonResponse({ status: 'ok', utc: '2026-01-01T00:00:00Z' }));
    vi.stubGlobal('fetch', fetchMock);

    await http.getRoot('/health/live');

    const [url] = fetchMock.mock.calls[0] as [string, RequestInit];
    expect(url).toBe('/health/live');
  });

  it('returns undefined for 204 responses', async () => {
    const fetchMock = vi.fn().mockResolvedValue(new Response(null, { status: 204 }));
    vi.stubGlobal('fetch', fetchMock);

    await expect(http.delete('/devices/1')).resolves.toBeUndefined();
  });
});
