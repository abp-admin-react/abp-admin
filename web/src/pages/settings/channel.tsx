import { PageContainer, ProCard } from '@ant-design/pro-components';
import { history, Link, useAccess, useLocation } from '@umijs/max';
import { Alert, Button, Collapse, Empty, Spin, Tabs, Typography } from 'antd';
import { useEffect, useState } from 'react';
import { getSettingGroup2, getSettingGroups } from '@/abp/settingUi';
import { pageBreadcrumb } from '@/components/PageHelp';
import { isNotFound } from '@/requestErrorConfig';
import {
  dedicatedSettingPages,
  orderAndPaymentSettings,
  type SettingPanelDefinition,
  selectSettingGroup,
  thirdPartyPaymentChannels,
} from './channelGroups';
import SettingGroupPanel from './SettingGroupPanel';

export function ChannelSettingsContent({
  panels,
  columns,
}: {
  panels: readonly SettingPanelDefinition[];
  columns?: 1 | 2;
}) {
  const [groups, setGroups] = useState<API.SettingGroup[]>([]);
  const [loading, setLoading] = useState(true);
  const [failed, setFailed] = useState(false);
  const [revision, setRevision] = useState(0);

  useEffect(() => {
    let active = true;
    setLoading(true);
    setFailed(false);
    setGroups([]);
    getSettingGroups()
      .then((availableGroups) => {
        if (active) {
          setGroups(
            panels.flatMap((panel) => {
              const group = selectSettingGroup(availableGroups, panel);
              return group ? [group] : [];
            }),
          );
        }
      })
      .catch((error: unknown) => {
        if (active) setFailed(!isNotFound(error));
      })
      .finally(() => {
        if (active) setLoading(false);
      });
    return () => {
      active = false;
    };
  }, [panels, revision]);

  const reload = () => {
    setLoading(true);
    setRevision((value) => value + 1);
  };

  if (loading) return <Spin aria-label="加载设置" />;
  if (failed) {
    return (
      <Alert
        type="error"
        showIcon
        title="加载设置失败"
        action={<Button onClick={reload}>重试</Button>}
      />
    );
  }
  if (!groups.length) {
    return <Empty description="暂无可管理的设置。" />;
  }
  if (groups.length === 1 && groups[0].groupName === 'Account') {
    return <LoginPolicy group={groups[0]} reload={reload} />;
  }
  return (
    <SettingGroupPanel group={groups} columns={columns} onChanged={reload} />
  );
}

const loginLabels: Record<string, string> = {
  Login: '无密码登录',
  Security: '邮箱安全',
  Session: '登录会话',
  Captcha: '验证码',
  Weixin: '微信',
  OtpAndMagicLink: '验证码或登录链接',
  MagicLinkOnly: '仅登录链接',
  OtpOnly: '仅验证码',
  Disabled: '不限制并发',
  LogoutFromAllDevices: '仅保留最新会话',
  LogoutFromSameTypeDevices: '同类设备仅保留最新会话',
  Image: '图片验证码',
};

function LoginPolicy({
  group,
  reload,
}: {
  group: API.SettingGroup;
  reload: () => void;
}) {
  const sections = new Map<string, API.SettingInfo[]>();
  for (const info of group.settingInfos ?? []) {
    const key =
      info.name?.split('.ExternalLogin.')[1]?.split('.')[0] ||
      getSettingGroup2(info);
    const fields = sections.get(key) ?? [];
    fields.push(info);
    sections.set(key, fields);
  }
  return (
    <Collapse
      accordion
      destroyOnHidden
      items={[...sections].map(([key, fields]) => {
        const enabled = fields.find(
          (info) =>
            info.name?.endsWith('.Enabled') ||
            info.name?.endsWith('.PreventEmailEnumeration'),
        )?.value;
        const mode = fields.find(
          (info) =>
            info.name?.endsWith('LoginMode') ||
            info.name?.endsWith('.Provider'),
        )?.value;
        const summary =
          enabled?.toLowerCase() === 'false'
            ? '未启用'
            : mode
              ? (loginLabels[mode] ?? mode)
              : enabled?.toLowerCase() === 'true'
                ? '已启用'
                : undefined;
        const label = loginLabels[key] ?? key;
        return {
          key,
          label:
            getSettingGroup2(fields[0]) === 'ExternalLogin'
              ? `${label} 登录`
              : label,
          extra: <Typography.Text type="secondary">{summary}</Typography.Text>,
          children: (
            <SettingGroupPanel
              group={{ ...group, settingInfos: fields }}
              onChanged={reload}
            />
          ),
        };
      })}
    />
  );
}

export function SettingsForm({ path }: { path: string }) {
  const page = dedicatedSettingPages[path];
  return (
    <ProCard>
      {page.description && (
        <Typography.Paragraph type="secondary">
          {page.description}
        </Typography.Paragraph>
      )}
      <ChannelSettingsContent columns={page.columns} panels={page.panels} />
    </ProCard>
  );
}

export function PaymentChannelSettings() {
  const { pathname, search } = useLocation();
  const query = new URLSearchParams(search);
  const channels = thirdPartyPaymentChannels;
  const active =
    channels.find(
      ({ key }) => key === (query.get('settingsChannel') ?? query.get('view')),
    ) ??
    channels.find(({ channel }) => channel === query.get('channel')) ??
    channels[0];

  return (
    <Tabs
      activeKey={active.key}
      destroyOnHidden
      onChange={(view) => {
        const next = new URLSearchParams(search);
        next.set('settings', 'channels');
        next.set('settingsChannel', view);
        history.push({ pathname, search: `?${next}` });
      }}
      items={channels.map(({ key, label, path }) => ({
        key,
        label,
        children: key === active.key ? <SettingsForm path={path} /> : null,
      }))}
    />
  );
}

export default function ChannelSettingsPage() {
  const access = useAccess();
  const { pathname, search } = useLocation();
  const grouped = pathname === '/configuration/payments';
  const view = new URLSearchParams(search).get('view');
  const section =
    orderAndPaymentSettings.find(({ key }) => key === view) ??
    orderAndPaymentSettings[0];
  const path = grouped ? section.path : pathname;
  const page = dedicatedSettingPages[path];
  const title = grouped ? '订单与收款设置' : page?.title;

  return (
    <PageContainer
      title={title}
      breadcrumb={
        title
          ? pageBreadcrumb(
              '业务中心',
              title,
              '选择要配置的订单或收款渠道，核对参数后保存。',
            )
          : undefined
      }
      extra={
        page?.recordsPath &&
        access.canViewCollectionPayments && (
          <Link to={page.recordsPath}>第三方收款</Link>
        )
      }
    >
      {!page || !access.canManagePaymentSettings ? (
        <Empty description="没有可管理的设置权限。" />
      ) : grouped ? (
        <Tabs
          activeKey={section.key}
          destroyOnHidden
          onChange={(key) => history.push(`${pathname}?view=${key}`)}
          items={orderAndPaymentSettings.map(
            ({ key, label, path: settingPath }) => ({
              key,
              label,
              children:
                key === section.key ? (
                  <SettingsForm path={settingPath} />
                ) : null,
            }),
          )}
        />
      ) : (
        <SettingsForm key={path} path={path} />
      )}
    </PageContainer>
  );
}
