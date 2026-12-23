import { type ProColumns, ProTable } from '@ant-design/pro-components';
import { App, Button, Input, Space, Tag, Typography } from 'antd';
import type React from 'react';
import { useRef, useState } from 'react';
import {
  createGdprRequest,
  deleteCurrentUserAccount,
  type GdprRequestDto,
  getGdprDownloadToken,
  getGdprDownloadUrl,
  isNewGdprRequestAllowed,
  queryGdprRequests,
} from '@/abp/gdpr';
import { listDefaults, useProQuery } from '@/components/table/useProQuery';

import { useAsyncData } from '@/hooks/useAsyncData';

const PersonalDataTab: React.FC<{ canDelete: boolean }> = ({ canDelete }) => {
  const { message, modal } = App.useApp();
  const { data: allowed, refresh } = useAsyncData(isNewGdprRequestAllowed);
  const [creating, setCreating] = useState(false);
  const deletePasswordRef = useRef('');

  const handleCreate = async () => {
    setCreating(true);
    try {
      await createGdprRequest();
      message.success('已发起个人数据收集请求，数据准备完成后可下载');
      await refresh();
      grid.refresh();
    } finally {
      setCreating(false);
    }
  };

  const handleDownload = async (record: GdprRequestDto) => {
    try {
      const token = await getGdprDownloadToken(record.id);
      window.open(
        getGdprDownloadUrl(record.id, token),
        '_blank',
        'noopener,noreferrer',
      );
    } catch {}
  };

  const handleDeleteAccount = () => {
    deletePasswordRef.current = '';
    modal.confirm({
      title: '永久删除账户',
      content: (
        <Space orientation="vertical" style={{ width: '100%' }}>
          <Typography.Text type="danger">
            员工账号将被匿名化并永久删除，个人数据请求记录一并清除。会员关联将解除，会员账号仍保留。
          </Typography.Text>
          <Typography.Text>请输入当前密码确认：</Typography.Text>
          <Input.Password
            placeholder="当前密码"
            onChange={(e) => {
              deletePasswordRef.current = e.target.value;
            }}
          />
        </Space>
      ),
      okText: '永久删除',
      okButtonProps: { danger: true },
      cancelText: '取消',
      onOk: async () => {
        const password = deletePasswordRef.current;
        if (!password) {
          message.error('请输入当前密码');
          return Promise.reject(new Error('password required'));
        }
        await deleteCurrentUserAccount(password);
        message.success('账户已删除，即将退出登录');
        setTimeout(() => window.location.reload(), 800);
      },
    });
  };

  const now = Date.now();
  const columns: ProColumns<GdprRequestDto>[] = [
    { sorter: true, title: '请求编号', dataIndex: 'id', width: 220 },
    {
      sorter: true,
      title: '请求时间',
      dataIndex: 'creationTime',
      width: 170,
      render: (_, row) => new Date(row.creationTime).toLocaleString(),
    },
    {
      sorter: true,
      title: '就绪时间',
      dataIndex: 'readyTime',
      width: 170,
      render: (_, row) => new Date(row.readyTime).toLocaleString(),
    },
    {
      sorter: true,
      title: '状态',
      dataIndex: 'ready',
      width: 110,
      render: (_, record) =>
        new Date(record.readyTime).getTime() <= now ? (
          <Tag color="success">已就绪</Tag>
        ) : (
          <Tag color="processing">准备中</Tag>
        ),
    },
    {
      fixed: 'right' as const,
      title: '操作',
      key: 'actions',
      width: 90,
      render: (_, record) => (
        <Button
          type="link"
          size="small"
          disabled={new Date(record.readyTime).getTime() > now}
          onClick={() => handleDownload(record)}
        >
          下载 ZIP
        </Button>
      ),
    },
  ];
  const grid = useProQuery<GdprRequestDto>(queryGdprRequests, {
    name: '个人数据请求',
    columns,
    search: { placeholder: '搜索请求编号' },
    kinds: { creationTime: 'date', readyTime: 'date', ready: 'boolean' },
  });

  return (
    <Space orientation="vertical" style={{ width: '100%' }} size="middle">
      <Space>
        <Button
          type="primary"
          loading={creating}
          disabled={!allowed}
          onClick={handleCreate}
        >
          发起数据收集请求
        </Button>
        {!allowed && (
          <Typography.Text type="secondary">
            请求过于频繁，请稍后再试
          </Typography.Text>
        )}
      </Space>

      <div className="admin-table-toolbar">{grid.searchBox}</div>
      <ProTable<GdprRequestDto>
        {...listDefaults}
        aria-label="个人数据请求"
        rowKey="id"
        columns={columns}
        {...grid.queryProps}
      />

      {canDelete && (
        <Button danger onClick={handleDeleteAccount}>
          永久删除我的员工账号
        </Button>
      )}
    </Space>
  );
};

export default PersonalDataTab;
