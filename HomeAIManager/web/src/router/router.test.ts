import { describe, expect, it } from 'vitest';
import router from './index';

describe('router', () => {
  it('exposes thirteen pages including chat', () => {
    const pages = router.getRoutes().filter((route) => typeof route.meta?.title === 'string');

    expect(pages).toHaveLength(13);
    expect(pages.map((route) => route.meta?.title)).toContain('首页仪表盘');
    expect(pages.map((route) => route.meta?.title)).toContain('AI 对话');
    expect(pages.map((route) => route.meta?.title)).toContain('虚拟设备控制台');
  });

  it('redirects unknown paths to the dashboard', async () => {
    await router.push('/path-that-does-not-exist');

    expect(router.currentRoute.value.path).toBe('/dashboard');
  }, 15000);
});
