# HomeAI Web 管理后台

Vue 3 + TypeScript + Vite + Element Plus。开发时通过 Vite 代理访问后端 `http://localhost:5080`。

## 命令

```powershell
npm install
npm run dev          # http://localhost:5173
npm run typecheck    # vue-tsc
npm run test:unit    # Vitest
npm run build        # 类型检查 + 生产构建
```

## 结构

```
src/
  api/           fetch 封装（ProblemDetails、关联 ID）与系统/适配器接口
  components/    通用组件（PagePlaceholder）
  layouts/       管理后台布局
  navigation/    菜单定义
  router/        路由与 12 个管理页面
  stores/        Pinia（系统健康/适配器状态）
  styles/        全局样式
  types/         API 类型
  views/         页面
```

## 说明

- 后端错误统一为 `application/problem+json`，`api/http.ts` 会转换为 `ApiError`（含 `code`、`correlationId`、`fields`）。
- 请求自动携带 `X-Correlation-Id`，可在后端日志中检索。
- 首页仪表盘为真实数据：`/health/live`、`/health/ready`、`/api/adapters`。
- 其余页面为 Phase 1 骨架，对应接口在 F2/F3/F4 接入，不展示编造数据。
