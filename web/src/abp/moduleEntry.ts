import { matchRoutes, type useAccess, type useAppData } from '@umijs/max';
import { isSafeMenuPath } from '@/utils/redirect';

type Access = ReturnType<typeof useAccess>;
type AccessKey = keyof Access;
type Candidate = { access: AccessKey; to?: string };

/** 同一路由的栏目可以有不同权限。键为模块声明的查询串，候选入口按顺序选择。 */
export type ModulePageEntries = Record<string, AccessKey | Candidate[]>;

export function resolveModuleEntry(
  href: string | null,
  clientRoutes: ReturnType<typeof useAppData>['clientRoutes'],
  access: Access,
): string | undefined {
  const visited = new Set<string>();
  function resolve(path: string | null): string | undefined {
    if (!isSafeMenuPath(path) || visited.has(path)) return;
    visited.add(path);
    const url = new URL(path, window.location.origin);
    const matches = matchRoutes(clientRoutes, url.pathname);
    if (!matches) return;
    const branch = matches.map(
      ({ route }) =>
        route as {
          access?: AccessKey;
          moduleEntries?: ModulePageEntries;
          path?: string;
        },
    );
    const page = branch[branch.length - 1];
    if (!page.path || page.path.endsWith('*')) return;
    if (branch.some((route) => route.access && access[route.access] !== true))
      return;
    // 仅发布带访问条件的业务入口。登录回调、404 等公共页面没有模块入口。
    if (!page.moduleEntries)
      return branch.some((route) => route.access) ? path : undefined;
    const rule = page.moduleEntries[url.search];
    if (typeof rule === 'string')
      return access[rule] === true ? path : undefined;
    for (const candidate of rule ?? []) {
      if (access[candidate.access] !== true) continue;
      const destination = candidate.to ? resolve(candidate.to) : path;
      if (destination) return destination;
    }
    return undefined;
  }
  return resolve(href);
}
