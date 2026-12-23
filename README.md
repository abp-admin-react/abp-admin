# abp-admin

基于 [ABP Framework 11.0.1](https://github.com/abpframework/abp/releases/tag/11.0.1)、.NET 11 和 Ant Design Pro v6（React 19 · Umi Max）的中后台管理**模板主仓库**。

本仓库维护管理端框架，以及随框架发布的收款、账本、订单、代币网关和 Webhooks 平台模块。派生项目在自己的仓库中开发专属业务模块，通过上游合并接收框架修复与升级。

| 角色 | 仓库 | 职责 |
| --- | --- | --- |
| 上游(本仓库,公开) | `github.com/abp-admin-react/abp-admin` | 框架、可复用的平台模块、业务模块样板和开发规范 |
| 派生项目(私有) | 各项目自己的仓库 | 业务模块、项目配置;`origin` 指向自己,`upstream` 指向本仓库 |

---

## 技术栈

| 端 | 技术 |
| --- | --- |
| 后端 | .NET 11 · ABP Framework 11.0.1 · EF Core 11（PostgreSQL 单提供程序）· Redis · Quartz · SignalR |
| 前端 | React 19 · antd 6 · Ant Design Pro v6 · Umi Max 4 · pnpm 10 · Vitest · Biome |
| 认证 | OpenIddict(OIDC,前后端分离,SPA 独立部署) |

本地开发默认使用后端 `https://localhost:44300`、前端 `http://localhost:8000` 和 PostgreSQL。只在本机访问的 Docker 体验栈初始平台超级管理员为 `superadmin`，默认口令为 `1q2w3E*`。

## 内置能力

- ABP 官方模块:Identity、OpenIddict、多租户、审计日志、后台作业(Quartz)、设置管理、语言管理
- 权限体系:权限定义(PermissionDefinitionProvider)+ 数据范围(DataScope)+ 操作限流
- 基础设施:分布式锁与 DataProtection 密钥走 Redis(多实例就绪,fail-fast 启动)、健康检查、Serilog
- 数据库:PostgreSQL 单提供程序,EF Core 迁移 + 存量库自动打戳;DbMigrator 支持分层配置加载(迁移机制详见 `docs/pg-migration-runbook.md`)
- 前端:登录/租户切换/菜单权限/OIDC 回调已接通,ABP 动态 API 对接封装在 `web/src/abp/`
- AI 协作规范:`.cursor/rules/` 内置 DDD 分层、应用层、授权等框架规约,人机共用一套标准

## 仓库结构

打开 [后端解决方案](backend/AbpAdmin.slnx) 可查看完整项目清单。API、OIDC 和 SignalR 由 [HttpApi.Host](backend/framework-app/AbpAdmin.HttpApi.Host) 承载，数据库迁移及种子由 [DbMigrator](backend/framework-app/AbpAdmin.DbMigrator) 执行。员工使用 [Web 管理端](web)。H5 与 Web 会员使用独立的 [Member.Host](backend/framework-app/AbpAdmin.Member.Host)，按需部署，详见[身份隔离与上线清单](docs/role-menu-authorization.md)。

| 要做的事 | 从哪里开始 |
| --- | --- |
| 修改可独立复用的查询库或 Elasticsearch 接入 | [框架库](backend/framework) |
| 修改身份、授权、菜单、API 或宿主数据库 | [框架应用](backend/framework-app)，按领域、应用契约、应用服务、HTTP 和 EF Core 分层 |
| 修改随底座发布的平台能力 | [平台模块](backend/modules/platform)，各模块维护自己的业务规则、设置和迁移 |
| 给派生项目新增专属业务 | [业务模块](backend/modules/biz)，从 [Biz.Template 样板](backend/modules/biz/AbpAdmin.Biz.Template) 起步 |
| 为对应改动找测试 | [框架与宿主测试](backend/test)、[平台模块测试](backend/test/modules/platform)、[业务模块测试](backend/test/modules/biz) |

第一次跟请求，可以从操作日志页的网格查询，经过前端请求函数，读到后端的 `OperationLogAppService.QueryAsync`。[页面](web/src/pages/operation-logs/index.tsx) · [客户端](web/src/abp/operationLogs.ts) · [应用服务](backend/framework-app/AbpAdmin.Application/OperationLogs/OperationLogAppService.cs)

---

## 快速开始

环境需要 [.NET 11 SDK](https://dotnet.microsoft.com/download/dotnet/11.0)、[Node.js 22+](https://nodejs.org/) 和 [pnpm 10](https://pnpm.io/zh/installation)。首次运行 HTTPS 后端前可执行 `dotnet dev-certs https --trust`。本机还原 Razor 资源使用 Yarn Classic 1.22.22 和下方指定版本的 ABP CLI，Docker 镜像已包含这一步。

已有部署升级前请先读 [ABP 11 升级与回退](docs/abp-11-upgrade.md)。重点核对证书与密钥、租户回调地址和文件表索引的维护窗口。

直接运行后端前，创建本地 PostgreSQL 数据库，将宿主 `Configuration/Database.json.example` 复制为同目录的 `Database.json` 并填写连接串。也可设置环境变量 `ConnectionStrings__Default`。

```bash
# 1) 从仓库根目录启动后端（新库初始化模式见下文）
dotnet tool restore
dotnet tool exec Volo.Abp.Studio.Cli@4.0.0 --configfile backend/NuGet.Config install-libs -wd backend/framework-app/AbpAdmin.HttpApi.Host
dotnet build backend/AbpAdmin.slnx
cd backend/framework-app/AbpAdmin.DbMigrator
dotnet run
cd ../AbpAdmin.HttpApi.Host
dotnet run                                              # https://localhost:44300/swagger

# 2) 另开终端，从仓库根目录启动前端
cd web
pnpm install
pnpm start                                             # http://localhost:8000
```

说明:

- 开发环境 Host 启动时会自动判断并执行待应用的迁移(`Database:AutoMigrateOnStartup`,默认 true);显式跑 DbMigrator / 生产环境(置 false)走迁移器。
- 一次性初始化可执行 `./backend/etc/scripts/initialize-solution.ps1`(编译 + install-libs + 迁移)，新库首次运行附加 `-NewDatabase`。
- 新项目建库首次运行迁移器时，设置环境变量 `Modules__InitializationMode=New`。Docker 的 `.env.example` 已为新库设置 `MODULES_INITIALIZATION_MODE=New`。该值在初始化成功前持续保留。连接已有数据库时使用 `Upgrade`，省略该值也按升级模式处理。
- 宿主管理员可从「平台管理 → 模块管理」调整已装配的可选模块。初始化完成后，重复执行迁移不会覆盖后台已保存的状态。运行期参数在相应功能页维护。
- 改框架表:改 `AbpAdminDbContext` 后执行 `dotnet ef migrations add`(命令见 `docs/pg-migration-runbook.md`),再跑一次 Migrator。业务模块(样板)同法。已应用的迁移不要改。

### Docker 一键起栈(全栈,前端唯一对外)

使用 Docker 可从源码构建并启动前端、后端、PostgreSQL 16、Redis 7 和一次性数据库迁移器。默认访问地址为 [http://localhost:8000](http://localhost:8000)，API、OIDC 和 SignalR 由前端 nginx 统一代理。

首次启动时，将仓库根目录的 `.env.example` 复制为 `.env`，为
`STRING_ENCRYPTION_PASSPHRASE` 填写用于加密设置的随机长字符串，再运行以下命令。同一个数据库后续启动时继续使用原加密口令。

```bash
docker compose up -d --build        # 起栈:db → 迁移/种子 → host → web(自动等待就绪)
# 前端/登录/API: http://localhost:8000  (纯 HTTP,无证书告警)
docker compose logs -f migrator host    # 迁移种子与后端日志
docker compose down                # 停栈(数据卷保留); -v 连数据一起删
```

本机体验栈初始化完成后，直接用 `superadmin` / `1q2w3E*` 登录平台。租户管理员在自己的租户仍使用 `admin`。员工准入、会员站点及存量升级见[账号与权限实施计划](docs/role-menu-authorization.md)。

- 新库默认不创建演示租户、部门、财务角色或演示账号。宿主和各租户独立维护自己的管理员。分配岗位权限前请看[账号、角色与菜单授权](docs/role-menu-authorization.md)。
- 仅在隔离的本机演示库设置 `SEED_IDENTITY_DEMO=true` 可创建演示集团、财务角色、演示用户和 `demo` 租户。演示账号使用公开口令，关闭开关不会删除已有数据。直接运行 .NET 时对应设置为 `App:SeedDemoData`。财务账簿数据与业务模板示例仍默认关闭，后者通过 `BIZ_TEMPLATE_SEED_SAMPLE_DATA` 单独启用。
- 端口和口令通过仓库根目录的 `.env` 设置。修改端口时同步更新 `WEB_HOST_PORT` 和 `WEB_PUBLIC_URL`，后者也用于 OIDC 回调。同端口的 `localhost` 与 `127.0.0.1` 会在登录前统一到配置的访问地址。前端默认绑定 `127.0.0.1`。其他变量见 Compose 文件头注释。
- 本机栈用 BuildKit 构建密钥生成自签证书。修改 `OPENIDDICT_CERT_PASSPHRASE` 时同时递增 `OPENIDDICT_CERT_REVISION`（默认 1），然后执行 `docker compose up -d --build host`。密钥内容不参与构建缓存，旧证书无法使用新口令。自签证书随本机镜像分发。升级 SDK 或重建缓存可能生成新的证书，即使口令相同也会使旧会话失效。生产环境请单独挂载证书并逐台验证旧会话。
- 对外开放时，设置自用的 `IDENTITY_ADMIN_PASSWORD`。已有数据库对外开放前，先在账号设置里更改现有管理员口令。
- Swagger 不在这套栈的对外路径里(生产姿态默认关闭且反代清单未含 `/swagger/`);确需经前端访问,按 compose 文件头 `App__EnableSwaggerInProduction` 注释同步三处配置。
- 后端跑 Production 姿态:Redis 缓存/分布式锁/DataProtection 密钥环/SignalR backplane、Quartz 持久化(`qrtz_*` 表由迁移器幂等建表)全部落在这套内联库上。
- 临时排查内网服务:`docker compose exec db psql -U postgres -d abpadmin`;宿主机 `pnpm start`(dev 模式)仍可直接对接本地后端 `https://localhost:44300`。
- 生产部署提示见文末「生产部署」;compose 栈面向本机体验。

#### 本机演示员工、会员和租户开通

仅在隔离的本机数据库中使用。默认关闭，保留 `SEED_IDENTITY_DEMO=false`。在根目录 `.env` 中设置 `SEED_IDENTITY_UI_DEMO=true`，为 `IDENTITY_UI_DEMO_PASSWORD` 和 `MEMBER_UI_DEMO_PASSWORD` 分别设置不同的强口令，每个至少 12 位。管理员用现有 `IDENTITY_ADMIN_PASSWORD`，会员站数据库用独立的 `MEMBER_DB_PASSWORD`，至少 20 位。请勿将这些值提交到仓库。

在仓库根目录启动服务。下面的命令使用 PowerShell 和已安装的 Edge，未指定浏览器通道时使用 Chrome。

```powershell
docker compose --profile members up -d --build
Set-Location web
pnpm install --frozen-lockfile
$env:PLAYWRIGHT_CHANNEL = 'msedge'
node --env-file=../.env scripts/seed-local-demo.mjs
```

迁移器只负责示例公司、部门、部门角色、两个对照员工和身份属性。脚本通过真实管理端和会员站补齐业务样本，仅接受回环地址。默认管理端为 `http://localhost:8000`，会员站为 `http://127.0.0.1:8010`。自定义端口时用 `WEB_PUBLIC_URL` 和 `MEMBER_TEST_ORIGIN` 指向同一套环境。

| 演示入口 | 可以验证的行为 |
| --- | --- |
| 员工与权限 → 员工账号、部门 | 将员工加入「演示·研发部」时继承 `ou-demo-reader`。用 `ou-demo-dev` 和运营部的 `ou-demo-ops` 对照。调离后只保留其他来源的授权。 |
| 员工与权限 → 用户身份属性 | 查看 `demo.project_code`、`demo.support_region` 和 `demo.badge_label`。在员工行的「更多 → 身份属性」查看示例值。 |
| 业务中心 → 会员管理 | 财务小林与会员小林使用同一邮箱 `finance@example.test`，分别用员工和会员口令登录。运营小周 `support@example.test` 只有会员查询角色。普通会员小叶 `customer@example.test` 没有员工账号。 |
| 租户管理 → 租户 | 新建的 `shop` 关联「示例·标准版」和「示例·团队协作」。在新建租户时可分别选择或留空。版本管功能，套餐管菜单，角色管操作。 |

重复运行会复用已有样本，不重置密码，不替换已有租户的版本或套餐。若同名员工、角色或关联与样本不符，先核实提示再操作。只需在现有演示库补版本与套餐时，给脚本加 `--catalog-only`，不会创建员工、会员或租户。脚本不会写入资金流水或发起交易。关闭开关不会删除已有数据。

在同一目录运行 `node --env-file=../.env scripts/e2e-workspace.mjs --read-only` 可检查导航、双向定位和员工安全记录。去掉 `--read-only` 会在隔离测试库进行员工调岗、套餐失效和租户重试等写入测试。详见[身份和权限验收](docs/role-menu-authorization.md)。

### 配置单一来源

`backend/framework-app/AbpAdmin.HttpApi.Host/` 集中管理基础设施配置。仓库提供 `Configuration/Database.json.example` 和 `Configuration/Security.json.example`。本地可按模板创建 `Database.json`、`Security.json`，或用宿主目录下的 `appsettings.secrets.json` 覆盖。三个本地文件均由 Git 忽略。

宿主和迁移器先读取宿主 `appsettings.json` 和 `Configuration/*.json`，再叠加各自的环境或程序配置。迁移器和 EF 设计时工具可读取宿主的本地连接串。容器和 CI 通过环境变量传入连接串 `ConnectionStrings__Default`。直接运行宿主时，Redis 默认关闭，可在 `Configuration/Cache.json` 中查看相关设置。

### 常用配置位置

| 要改什么 | 文件 |
| --- | --- |
| 服务地址、CORS、连接串、Redis、OpenIddict 客户端回调 | `backend/framework-app/AbpAdmin.HttpApi.Host/Configuration/` |
| 后端启动 URL | `backend/framework-app/AbpAdmin.HttpApi.Host/Properties/launchSettings.json` |
| 首次初始化的管理员口令 | Docker 通过 `.env` 的 `IDENTITY_ADMIN_PASSWORD` 覆盖本机默认值，直接运行迁移器使用 `Identity__AdminPassword` |
| 前端开发代理目标 | `web/config/proxy.ts` |
| OIDC 授权地址 / ClientId / Scope | `web/src/abp/env.ts`(ClientId 须与 Host `OpenIddict` 节一致) |
| 路由 / 菜单、布局主题 | `web/config/routes.ts`、`web/config/defaultSettings.ts` |

改后端端口时至少同步三处:Host `launchSettings` / `appsettings`、`web/config/proxy.ts`、`web/src/abp/env.ts`。

---

## 新增一个业务模块(标准流程)

业务代码**物理隔离**是本模板升级顺滑的前提。按业务量级二选一:

### A. 子系统级业务 → 复制 `AbpAdmin.Biz.Template` 样板模块(推荐)

`AbpAdmin.Biz.Template` 是自包含业务模块样板:实体/DTO/服务/权限/本地化/DbContext 全部在这一个工程里。建表走模块内 EF 迁移(`Migrations/` 目录,由 `BizTemplateDbSchemaMigrator` 执行,记到 `__BizTemplate_EFMigrationsHistory`,与宿主 `__EFMigrationsHistory` "两本账"互不干扰)。

新增业务三步:

1. 复制 `backend/modules/biz/AbpAdmin.Biz.Template`，在 `backend/test/modules/biz/` 下复制相应测试工程，再替换 `BizTemplate` 词根（工程名、目录、RootNamespace 和常量）
2. 改表时执行 `dotnet ef migrations add`(命令同上,`--project` 指向模块工程、`--context BizTemplateDbContext`),不要改已经应用的迁移
3. 宿主接线:`AbpAdmin.HttpApi.Host` 与 `AbpAdmin.DbMigrator` 各加一行 csproj 引用 + `DependsOn` 一行

框架迁移循环(`AbpAdminDbMigrationService`)自动枚举所有 `IAbpAdminDbSchemaMigrator` 实现,模块迁移器显式注册一行即被扫到——**业务建表不产生任何框架仓库改动**。

**数据权限示例**:模块内 `BizDataScopeDemo`(实体/服务/迁移)演示业务模块如何消费框架数据权限基建——实体实现 `IHasDataScope` + 模块 DbContext 带同款数据范围筛选器,业务查询零过滤代码,写入侧校验显式归属组织必须在当前数据范围内;可运行页面在 `web/src/pages/biz-template/data-scope`(路由 `/biz-template/data-scope`,权限 `BizTemplate.DataScopeDemo`),过滤契约测试在 `backend/test/modules/biz/AbpAdmin.Biz.Template.Tests/DataScopes/`。框架侧 `/data-scope-demo` 演示页退役时,引用改指本示例。**整模块移除时的前端足迹清单**:`web/config/routes.ts`、`web/src/access.ts`(canManageBizDataScopeDemo)、`web/src/locales/{zh-CN,en-US}/menu.ts`、`web/src/pages/menus/routeRegistry.ts`、`web/src/abp/bizDataScopeDemo.ts` 与页面目录本身。

配置按三层落位(样板模块内三层都有带注释的实例,照着扩):

1. 基础设施配置(连接串/Redis/端口)只进宿主 `appsettings.json`——框架配置唯一来源,业务模块只读不写
2. 模块部署期配置(换环境要变、改完要重启:第三方密钥、业务开关)放模块内 `Configuration/`——强类型 Options + 模块自带 JSON,Content 复制随模块走,宿主零改动;宿主同名节/secrets/环境变量可覆盖
3. 运行期业务参数用模块自带 `SettingDefinitionProvider`，由所属功能页复用设置表单，存储走框架 SettingManagement。仅声明 Group1 的已有扩展继续从「平台管理 → 扩展配置」进入。宿主专用参数使用 `WithProviders("G","D")` 声明全局写入和默认回退，表单会标出在当前作用域无法修改的字段。

需要支持整套部署启停的模块自行注册 `IDeploymentModuleDefinitionProvider`，提供稳定 ID、启用依赖和配置入口。业务准入检查放在创建新业务副作用之前，历史、回调与已受理流程按领域规则处理。模块可参考 `BizTemplateMenuContributor` 自行登记带稳定 Key 的默认菜单。框架的菜单模板升级保留原菜单 ID 与自定义字段。升级带有租户快照的存量部署时运行 DbMigrator。详见[后台导航与模块启停开发计划](docs/admin-navigation-module-development-plan.md)。

约定:模块内不建跨上下文外键/导航(跨模块用 Id + 应用层组合);权限 Provider 与本地化资源随模块自持,不写进框架集中文件。凭证类敏感值不进模块 JSON 基线(随源码入库),走 secrets 文件或环境变量。

### B. 小功能(几张表)→ 轻模块

直接按层追加:实体进 `Domain/Xxx/`、常量进 `Domain.Shared/Xxx/`、映射配置进 `EFCore/Configs/Xxx/`、迁移追加——全是追加式改动,merge 冲突可控。判据:预计产生 3 个以上非追加式框架文件改动,或有独立生命周期诉求(后台任务/独立配置),就用 A。

参考:[ABP 分层模板文档](https://abp.io/docs/latest/solution-templates/layered-web-application) · [BookStore 教程](https://abp.io/docs/latest/tutorials/book-store/part-1)

## 派生一个新项目

```bash
git clone https://github.com/abp-admin-react/abp-admin.git your-project
cd your-project
git remote set-url origin https://your-git/your-project.git   # 指向自己的仓库并 push
git remote add upstream https://github.com/abp-admin-react/abp-admin.git
```

日常跟随上游升级:

```bash
git fetch upstream && git merge upstream/main
```

纪律(保证升级永远顺滑):

1. 业务代码只进独立模块工程,不散装改框架层
2. 框架要改,回上游改好再 merge 下来;绝不从派生项目向上游 push
3. 上游只保留通用能力,业务特性一律留在派生项目

---

## 编译与测试

> 后端测试依赖 **Docker**(Testcontainers 自动拉起 `postgres:16` 容器,每个测试进程一个、随进程回收;镜像可用环境变量 `ABPADMIN_TEST_PG_IMAGE` 覆盖)。跑测试前确认 Docker 已安装且守护进程在运行。

```bash
# 后端(backend/)
dotnet build && dotnet test
dotnet publish backend/framework-app/AbpAdmin.HttpApi.Host/AbpAdmin.HttpApi.Host.csproj -c Release -o ./publish/host

# 前端(web/)
pnpm build      # 产物 web/dist
pnpm test       # Vitest
pnpm tsc        # 类型检查
```

## 生产部署

- 生产环境需要 OpenIddict 签名证书(`openiddict.pfx`,口令对应 `AuthServer:CertificatePassPhrase`;生成方式见 [OpenIddict 证书配置](https://documentation.openiddict.com/configuration/encryption-and-signing-credentials.html))
- 生产连接串和证书口令通过环境变量注入。本地覆盖配置可放在 Git 忽略的 `appsettings.secrets.json`。
- 多实例部署:打开 `Redis:IsEnabled`(分布式锁与 DataProtection 密钥依赖 Redis),`Database:AutoMigrateOnStartup` 置 false,由 DbMigrator/CI 负责迁移
- 多机房(异地灾备)部署:铁律见 [docs/framework-contracts.md §7](docs/framework-contracts.md),操作手册见 [docs/dr-runbook.md](docs/dr-runbook.md)
- 其余见 [ABP Deployment](https://abp.io/docs/latest/Deployment/Index)

## License

[MIT](LICENSE)
