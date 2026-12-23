import { type ProColumns, ProTable } from '@ant-design/pro-components';
import { App, Button, Form, Input, Modal, Space, Typography } from 'antd';
import type React from 'react';
import { useState } from 'react';
import {
  type LinkedAccountDto,
  linkAccount,
  queryLinkedAccounts,
  switchToLinkedAccount,
  unlinkAccount,
} from '@/abp/accountLink';
import { applyImpersonatedTokens } from '@/abp/oidc';
import { listDefaults, useProQuery } from '@/components/table/useProQuery';

const extractErrorMessage = (error: unknown, fallback: string) => {
  const detail = (
    error as { response?: { data?: { error?: { message?: unknown } } } }
  )?.response?.data?.error?.message;
  return typeof detail === 'string' && detail ? detail : fallback;
};

const LinkedAccountsTab: React.FC = () => {
  const { message, modal } = App.useApp();
  const [linkModalOpen, setLinkModalOpen] = useState(false);
  const [linking, setLinking] = useState(false);
  const [switchingId, setSwitchingId] = useState<string>();
  const [form] = Form.useForm();

  const handleLink = async () => {
    const values = await form.validateFields();
    setLinking(true);
    try {
      await linkAccount({
        userNameOrEmail: values.userNameOrEmail.trim(),
        password: values.password,
      });
      message.success('账号已关联');
      setLinkModalOpen(false);
      form.resetFields();
      grid.refresh();
    } catch (error) {
      message.error(
        extractErrorMessage(error, '关联失败：账号不存在、已停用或密码错误'),
      );
    } finally {
      setLinking(false);
    }
  };

  const handleSwitch = async (record: LinkedAccountDto) => {
    modal.confirm({
      title: `切换到 ${record.userName}？`,
      content:
        '切换后使用该员工的权限，页面将刷新。变更准入、管理会员或再次切换需要本人重新登录。',
      okText: '切换',
      onOk: async () => {
        setSwitchingId(record.linkId);
        try {
          const result = await switchToLinkedAccount(record.linkId);
          await applyImpersonatedTokens(result);
          message.success(`已切换到 ${record.userName}，正在刷新…`);
          window.location.reload();
        } catch {
          message.error('切换失败，请重试');
        } finally {
          setSwitchingId(undefined);
        }
      },
    });
  };

  const handleUnlink = (record: LinkedAccountDto) => {
    modal.confirm({
      title: `解除与 ${record.userName} 的关联？`,
      content: '解除后将不能再一键切换到该账号（可重新绑定）。',
      okText: '解除关联',
      okButtonProps: { danger: true },
      onOk: async () => {
        await unlinkAccount(record.linkId);
        message.success('已解除关联');
        grid.refresh();
      },
    });
  };

  const columns: ProColumns<LinkedAccountDto>[] = [
    { sorter: true, title: '用户名', dataIndex: 'userName', width: 160 },
    { sorter: true, title: '邮箱', dataIndex: 'emailAddress', width: 220 },
    {
      fixed: 'right' as const,
      title: '操作',
      width: 200,
      render: (_, record) => (
        <Space>
          <Button
            size="small"
            type="primary"
            loading={switchingId === record.linkId}
            onClick={() => handleSwitch(record)}
          >
            切换到此账号
          </Button>
          <Button size="small" danger onClick={() => handleUnlink(record)}>
            解除关联
          </Button>
        </Space>
      ),
    },
  ];
  const grid = useProQuery<LinkedAccountDto>(queryLinkedAccounts, {
    name: '关联员工账号',
    columns,
  });

  return (
    <Space orientation="vertical" style={{ width: '100%' }} size="middle">
      <Typography.Paragraph type="secondary" style={{ marginBottom: 0 }}>
        仅可切换同一租户内本人已开通后台准入的普通员工账号。切换后使用目标员工的权限。关联前台会员请到“关联本人会员”。
      </Typography.Paragraph>
      <Button type="primary" onClick={() => setLinkModalOpen(true)}>
        关联其他员工账号
      </Button>

      <div className="admin-table-toolbar">{grid.searchBox}</div>
      <ProTable<LinkedAccountDto>
        {...listDefaults}
        aria-label="关联员工账号"
        rowKey={(data) => data.linkId}
        columns={columns}
        {...grid.queryProps}
      />

      <Modal
        title="关联其他员工账号"
        open={linkModalOpen}
        onCancel={() => setLinkModalOpen(false)}
        onOk={handleLink}
        confirmLoading={linking}
        okText="关联"
        destroyOnHidden
      >
        <Form form={form} layout="vertical">
          <Form.Item
            name="userNameOrEmail"
            label="对方用户名或邮箱"
            rules={[{ required: true, message: '请输入对方用户名或邮箱' }]}
          >
            <Input placeholder="用户名或邮箱" autoComplete="off" />
          </Form.Item>
          <Form.Item
            name="password"
            label="对方账号密码"
            rules={[
              { required: true, message: '请输入对方账号密码以确认身份' },
            ]}
          >
            <Input.Password
              placeholder="用于证明该账号归你所有"
              autoComplete="new-password"
            />
          </Form.Item>
        </Form>
      </Modal>
    </Space>
  );
};

export default LinkedAccountsTab;
