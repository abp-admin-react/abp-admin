import { ProCard } from '@ant-design/pro-components';
import { useAccess } from '@umijs/max';
import { Space } from 'antd';
import type { ReactNode } from 'react';
import {
  ConfigurationLink,
  ConfigurationPage,
  useConfigurationLocation,
} from '@/components/ContextConfiguration';
import { ChannelSettingsContent } from './channel';
import {
  EmailSettingsPanel,
  TimezoneSettingsPanel,
} from './StandardSettingPanels';

const tenantPanels = [{ groupName: 'Saas' }];
const auditPanels = [{ groupName: 'Audit' }];
const smsPanels = [{ groupName: 'Sms', title: '短信' }];
const legacyNotificationPanels = [
  { groupName: 'Mail', title: '邮件' },
  ...smsPanels,
];

type ConfigurationOwner = 'tenant' | 'audit' | 'notification' | 'timezone';

const owners = {
  tenant: {
    parent: '租户管理',
    title: '租户策略',
    section: 'policy',
    help: '设置平台统一的租户管理规则。单个租户的功能和菜单请在租户列表中调整。',
  },
  audit: {
    parent: '接口审计日志',
    title: '保留策略',
    section: 'retention',
    help: '设置审计日志的保留期限。缩短期限前请确认历史记录是否仍需留存。',
  },
  notification: {
    parent: '通知管理',
    title: '发送渠道',
    section: 'channels',
    help: '配置通知的发送方式和服务商参数。发送结果可在通知管理中查询。',
  },
  timezone: {
    parent: '语言与区域',
    title: '默认时区',
    section: 'timezone',
    help: '设置系统默认时区，统一没有单独指定时区时的时间显示。',
  },
};

export default function FrameworkConfiguration({
  owner,
  children,
}: {
  owner: ConfigurationOwner;
  children: (configurationEntry?: ReactNode) => ReactNode;
}) {
  const access = useAccess();
  const { setting, link } = useConfigurationLocation();
  const definition = owners[owner];
  const canConfigure = {
    tenant: access.canManageTenantPolicy,
    audit: access.canManageSettings,
    notification: access.canManageNotificationChannels,
    timezone: access.canManageTimezone,
  }[owner];
  const canViewRecords = {
    tenant: access.canManageTenants,
    audit: access.canManageAuditLogs,
    notification: access.canManageNotifications,
    timezone: access.canManageLanguages,
  }[owner];

  if (canConfigure && (setting === definition.section || !canViewRecords)) {
    return (
      <ConfigurationPage
        parent={definition.parent}
        title={definition.title}
        help={definition.help}
        returnTo={canViewRecords ? link() : undefined}
      >
        <ProCard>
          {owner === 'tenant' && (
            <ChannelSettingsContent panels={tenantPanels} />
          )}
          {owner === 'audit' && <ChannelSettingsContent panels={auditPanels} />}
          {owner === 'timezone' && <TimezoneSettingsPanel />}
          {owner === 'notification' && (
            <Space
              orientation="vertical"
              size="large"
              style={{ width: '100%' }}
            >
              {access.canManageEmailing && <EmailSettingsPanel />}
              {access.canManageSettings && (
                <ChannelSettingsContent
                  panels={
                    access.canManageEmailing
                      ? smsPanels
                      : legacyNotificationPanels
                  }
                />
              )}
            </Space>
          )}
        </ProCard>
      </ConfigurationPage>
    );
  }

  return children(
    canConfigure ? (
      <ConfigurationLink to={link(definition.section)}>
        {definition.title}
      </ConfigurationLink>
    ) : undefined,
  );
}
