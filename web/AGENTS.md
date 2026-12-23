# Web 前端 Agent 说明（Cursor）

本目录是 AbpAdmin 管理端，只用 **Cursor**，不用 Claude Code。

## 读这些

- Cursor rules：`.cursor/rules/`（技术栈 `web-stack`、ABP 业务边界 `abp-frontend`）
- 仓库级 rules：`../.cursor/rules/web/`
- MCP：`.cursor/mcp.json`（官方 `@ant-design/cli mcp`）

官方文档：https://ant.design/docs/react/for-agents-cn

## 命令

```bash
pnpm start
pnpm build
pnpm lint
pnpm exec antd info Button
pnpm exec antd lint ./src
```

包管理只用 pnpm。不要覆盖 `src/abp/**`（手写主服务层）。`src/services/**` 的定位见下节。

## 服务层约定（AI 手写，无代码生成）

openapi 生成器已退役，前端 API 层不再有「生成物」，全部由 AI 对照后端契约手写维护：

- **唯一主层是 `src/abp/**`**：新增端点只写进这里。写之前先读后端 `AbpAdmin.Application.Contracts` 里对应的 AppService 接口与 DTO（路由 = `/api/app/<service>/<method>` 按 ABP 动态 API 规则推导），函数用语义化命名（如 `moveOrganizationUnit`），类型就地定义或放 `src/abp/types.ts`。
- URL 一律写**相对路径**（`/api/app/...`）、无 baseURL——开发请求走 umi 代理（`config/proxy.ts`），不要写死后端地址；**查询参数用 PascalCase**（`SkipCount` / `MaxResultCount`，ABP 模型绑定默认口径），camelCase→PascalCase 适配收在 `src/abp` 函数内，页面不感知。
- **`src/services/abpadmin/` 是历史 openapi 生成物，已冻结**：不再新增、不再重新生成、页面不要再新接入。仅剩存量域仍在用（language/languageText、myNotification/notificationManagement、textTemplate，以及 `src/abp/settingUi.ts`、`dataDictionary.ts`、`proModules.ts` 的委托目标 auditLog 等）——**哪个域要改动时，顺手整域迁入 `src/abp` 并删除对应生成文件**，逐步清空。
- `src/services/` 下 ant-design-pro / abp-admin-web 两套脚手架演示残留已随唯一消费者（table-list 演示页）一并删除，勿再引入。
- **404 全局静默契约**：`requestErrorConfig` 对 404 不弹全局错误（业务语义：不存在/未配置）。页面层读端点存在该语义时**必须**用 `isNotFound` 分流降级（对照实现 `src/abp/dataScope.ts`），否则用户点了个"没反应"；其余错误码照常全局提示。全栈契约地图见仓库根 `docs/framework-contracts.md`。
- **客户错误路径**：客户调用只走 `src/abp/customer`（独立 fetch，禁止导入 Umi `request` / `requestErrorConfig` / antd）。`skipErrorHandler` 只关闭展示，不能绕过归一。公开码快照是 `public-error-catalog.json`，由后端 `PublicErrorContractSnapshotTests` 写入；不要手改内部映射。示例页 `pages/framework/customer-errors-demo` 只在非 production 路由注册，生产构建产物不得包含该页。管理 404 静默不适用于客户库。
- 契约漂移以**后端 Contracts 为事实源**：改后端接口时同步改 `src/abp` 对应函数；`pnpm tsc` 只兜底类型层面的不一致，不再承担生成物漂移检测（该机制随生成器退役）。
- **可空性镜像规则（机器强制）**：镜像字段可空性必须逐字段对齐后端 C#——`T?` / 可空引用 ⇔ TS 的 `T | null`，非空 ⇔ 不加 `| null`。任何生成器都不可信（umi `nullable` 是「可选即 null」的粗开关；ABP 官方 Angular 代理也丢可空性，见 abp#22798/#25176）。后端 `FrontendContractSnapshotTests`（Contracts/Snapshots/frontend-contract-shapes.json）会把前端消费的 DTO 形状反射为快照：改后端契约该测试必红，此时同步镜像后用 `FRONTEND_CONTRACT_SNAPSHOT_UPDATE=1` 重跑刷新快照、与镜像变更同提交。前端新消费一个 DTO 时，把类型加进该测试的 `SeedTypes`（嵌套 DTO 自动递归）。

## 业务表格

- 员工目录遵循[员工名单与字段可见性](../docs/role-menu-authorization.md#员工名单与字段可见性)。先按有效权限生成列和筛选项，再套用列偏好。列设置和查询记忆不能恢复已撤权的字段。范围或授权变化时清空旧详情、勾选与失效条件，忽略旧请求的迟到结果。
- 账号级权限决定页面入口。详情、编辑、字段和行操作还需依据服务端返回的该行权限。不得用明文格式猜测授权，或把无权状态显示为否、零。目标调岗后仍在名单内时也要替换已失效字段并收回编辑能力。历史导出沿用列表的导出入口，下载必须使用当前登录身份。
- 联系方式明文和安全信息分别判断，不能从编辑权限推断。无权状态不显示为“否”或零。编辑时禁止把掩码回写到原始字段。范围设置复用 `DataScopeModal`，按用途隔离载入和保存。
- 部门成员调动时，旁观者本人的权限可能没有变化。正在显示员工资料的列表按 `EmployeeDirectoryChanged` 原条件重查，已打开的详情只使用新结果，不能从旧行重新打开已移出范围的人。

- 普通主列表在 `useProQuery` 的选项中设置 `remember: true`，记住最近成功的查询。先传 `columns` 和默认分页再展开 `queryProps`。切换目录等独立对象时 `recordId` 与 ProTable 的 `key` 一致，可叠加的业务筛选继续用 `scope`。弹窗、临时明细和个人安全信息不默认记忆。
- 普通页面只在当前工作标签刷新。列设置开启时显式设 `options.reload: false`。保留写入后的局部重查。仅失败时显示重试，同组请求只给一个入口。确需保留现场时用「刷新菜单树」等具体名称。
- 服务端分页列表、目录、抽屉和主从表使用 `@ant-design/pro-components` 的 `ProTable`，原生 `ProColumns`、`request`、`params` 和 `actionRef`。页码、排序和加载交给 ProTable，列设置按需用 `columnsState`，勾选用 `rowSelection`。简单明细、树形、父页面已控制数据的场景用 antd `Table`。直接渲染官方组件，不添加通用表格外壳、列翻译层或 AG Grid 依赖。
- 默认显示记录和必要操作，关键词以外的查询按需展开，收起保留条件并显示数量。操作按权限精简，少量数据自然撑高，只有一页隐藏分页。保留稳定行键、键盘操作和窄屏可读性。
- 沿用 `src/abp` 的 `GridQuery`。先在后端授权范围内筛选、排序，再分页。只有完整集合可本地查询。切换条件防止过期响应覆盖，金额精度、UTC、导出条件、勾选范围和字段权限必须保持。详见[管理端表格设计](../docs/admin-web-grid-design.md)。
