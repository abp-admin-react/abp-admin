# AbpAdmin Web

AbpAdmin 管理端前端：基于 Ant Design Pro v6（Umi Max + React 19 + antd 6 + Tailwind v4）定制，对接 ABP 后端（`../backend/framework-app/AbpAdmin.HttpApi.Host`）。

## 常用命令

```bash
pnpm install        # 安装依赖（只用 pnpm，Node ≥ 22）
pnpm start          # 开发服务器 http://localhost:8000（代理到后端）
pnpm tsc            # 类型检查
pnpm test           # Vitest
pnpm build          # 生产构建（产物 dist/）
```

## 登录与导航回归

`pnpm test` 在 Vitest 中运行所有前端单元和组件测试。登录页覆盖宿主、租户和登录发起，回调页覆盖一次性处理、成功落地和失败重试。登录表单由服务端的 `/Account/Login` 渲染。不要为这些测试启动模板的 Mock 服务，也无需排除单独的测试文件。

在独立的本机 Docker 测试库上运行以下脚本。设置 `ROLE_TEST_ORIGIN` 为管理端地址，`ROLE_TEST_ADMIN_PASSWORD` 为该库的宿主登录密码，`PLAYWRIGHT_CHANNEL` 对应本机浏览器（如 `msedge`）。宿主默认登录名为 `superadmin`。OIDC 只登记基础域名时使用 `ROLE_TEST_TENANT_ENTRY=query`。脚本会写入测试数据和配置，请勿指向日常使用的实例。连续测试需留意登录频率限制。

```bash
node scripts/e2e-phase2.mjs
node scripts/e2e-abp-modules.mjs
node scripts/e2e-pro-replica.mjs
```

员工、会员站点与并发测试还需要会员服务和独立数据库，见[员工与会员 Docker 测试](../docs/employee-member-docker-test.md)。

本机演示样本按[根目录的步骤](../README.md#本机演示员工会员和租户开通)生成。在已有预览库运行 `node --env-file=../.env scripts/e2e-workspace.mjs --read-only`，验证工作台、员工和会员双向定位、安全记录、切页宽度、标签关闭和单页刷新。租户列表会验证排序、空结果、未提交输入、切回和清空。隔离库中去掉 `--read-only` 可测试多部门调岗、套餐变更与重试。

原来排除的 `login.test.tsx` 使用 Umi TestBrowser 和 Jest 快照，断言 Ant Design Pro 模板的模拟登录接口。当前登录已经改为服务端表单和 OIDC 回调。Vitest 负责检查页面发起、异常恢复和回调生命周期，`e2e-phase2.mjs` 使用实际浏览器检查登录表单、回调和落地页。

## 约定

- AI 协作规则见 [AGENTS.md](./AGENTS.md) 与 `.cursor/rules/`；仓库级规则见 `../.cursor/rules/`。
- 新接口在 `src/abp/**` 维护请求和 DTO 镜像，用后端 `FrontendContractSnapshotTests` 校对契约。存量 `src/services/**` 按 [AGENTS.md](./AGENTS.md) 随对应模块迁移。
- 依赖升级与「对齐官方 Pro 模板」流程见根 [README.md](../README.md) 第六节。
- 本项目自 ant-design-pro v6.0.3 定制而来，许可证见 [LICENSE](./LICENSE)；上游文档 https://pro.ant.design/
