import { PageContainer } from '@ant-design/pro-components';
import { Link, useAccess, useLocation } from '@umijs/max';
import { Flex, Result, Typography } from 'antd';
import type { ReactNode } from 'react';
import { pageBreadcrumb } from '@/components/PageHelp';
import { useMenuPaths } from '@/hooks/useMenuPaths';
import { ChannelSettingsContent } from '@/pages/settings/channel';

const sessions = '/administration/identity/sessions';
const logs = '/administration/identity/security-logs';
const accountPanels = [{ groupName: 'Account' }];

export default function LoginSecurityPage({
  children,
}: {
  children: ReactNode;
}) {
  const access = useAccess();
  const paths = useMenuPaths();
  const { pathname: path, search } = useLocation();
  const pathname = path.replace(/\/+$/, '');
  const sections = [
    {
      href: sessions,
      title: '登录会话',
      help: '查看员工在哪些设备上登录。点击昵称旁的图标可复制员工 ID，发现异常可撤销会话。',
      allowed: paths.has(sessions) && access.canManageSessions,
    },
    {
      href: logs,
      title: '登录记录',
      help: '查看登录成功、失败和其他安全事件，排查账号访问异常。',
      allowed: paths.has(logs) && access.canManageSecurityLogs,
    },
    {
      href: `${logs}?settings=policy`,
      title: '登录策略',
      help: '设置登录方式和并发登录规则。保存前请确认员工仍有可用的登录方式。',
      allowed: paths.has(logs) && access.canManageSettings,
    },
  ].filter((section) => section.allowed);
  const policy =
    pathname === logs &&
    access.canManageSettings &&
    (!access.canManageSecurityLogs ||
      new URLSearchParams(search).get('settings') === 'policy');
  const current = sections.find(
    (section) =>
      section.href === (policy ? `${logs}?settings=policy` : pathname),
  );
  if (!paths.size) return null;
  if (!current) return <Result status="403" title="当前菜单未开放此项" />;
  const title = sections.length > 1 ? '登录与安全' : current.title;
  return (
    <PageContainer
      title={title}
      breadcrumb={pageBreadcrumb('员工与权限', title, current.help)}
    >
      {sections.length > 1 && (
        <nav aria-label="登录与安全" style={{ marginBottom: 20 }}>
          <Flex gap={24} wrap>
            {sections.map((section) =>
              section === current ? (
                <Typography.Text strong aria-current="page" key={section.href}>
                  {section.title}
                </Typography.Text>
              ) : (
                <Link key={section.href} to={section.href}>
                  {section.title}
                </Link>
              ),
            )}
          </Flex>
        </nav>
      )}
      {policy ? <ChannelSettingsContent panels={accountPanels} /> : children}
    </PageContainer>
  );
}
