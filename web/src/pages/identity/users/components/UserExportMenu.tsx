import { DownloadOutlined, DownOutlined } from '@ant-design/icons';
import { useQuery } from '@tanstack/react-query';
import { Alert, App, Button, Dropdown, Modal, Space, Table } from 'antd';
import { useEffect, useRef, useState } from 'react';
import type { GridQuery } from '@/abp/gridQuery';
import {
  downloadExportFile,
  exportIdentityUserQuery,
  getUserExportFiles,
  InvalidEmployeeExportError,
  type UserExportFileDto,
} from '@/abp/identity';
import { isNotFound } from '@/requestErrorConfig';
import { formatForDisplay } from '@/utils/time';

function ExportHistory({
  account,
  onClose,
}: {
  account: string;
  onClose: () => void;
}) {
  const { message } = App.useApp();
  const { data, isFetching, error, refetch } = useQuery({
    queryKey: ['employee-export-files', account],
    queryFn: ({ signal }) => getUserExportFiles(signal),
    gcTime: 0,
    retry: false,
  });
  const [downloading, setDownloading] = useState<string>();
  const active = useRef<AbortController | null>(null);
  useEffect(() => () => active.current?.abort(), []);

  async function download(file: UserExportFileDto) {
    if (active.current) return;
    const controller = new AbortController();
    active.current = controller;
    setDownloading(file.id);
    try {
      await downloadExportFile(file, controller.signal);
    } catch (cause) {
      if (controller.signal.aborted) return;
      const status = (cause as { response?: { status?: number } })?.response
        ?.status;
      if (status === 403)
        message.warning('当前权限或员工范围不允许下载这份文件，请重新导出。');
      else if (isNotFound(cause))
        message.warning('文件不存在或已过期，请重新导出。');
      else
        message.error(
          cause instanceof InvalidEmployeeExportError
            ? cause.message
            : '下载失败，请稍后重试。',
        );
    } finally {
      active.current = null;
      setDownloading(undefined);
    }
  }

  return (
    <Modal open onCancel={onClose} title="历史导出" footer={null} width={620}>
      <p>
        仅显示本人最近 20 份已生成的后台导出。下载时会重新核实权限和员工范围。
      </p>
      {error ? (
        <Alert
          type="error"
          showIcon
          title="历史导出加载失败"
          action={<Button onClick={() => void refetch()}>重试</Button>}
        />
      ) : (
        <Table<UserExportFileDto>
          size="small"
          rowKey="id"
          pagination={false}
          loading={isFetching}
          dataSource={data}
          scroll={{ y: 360 }}
          locale={{ emptyText: '暂无已生成的文件' }}
          columns={[
            { title: '文件名', dataIndex: 'fileName', ellipsis: true },
            {
              title: '生成时间',
              dataIndex: 'creationTime',
              width: 180,
              render: (value) => formatForDisplay(value),
            },
            {
              title: '操作',
              width: 80,
              render: (_, file) => (
                <Button
                  type="link"
                  size="small"
                  loading={downloading === file.id}
                  disabled={!!downloading && downloading !== file.id}
                  onClick={() => void download(file)}
                >
                  下载
                </Button>
              ),
            },
          ]}
        />
      )}
      {!error && (
        <Button type="link" loading={isFetching} onClick={() => void refetch()}>
          刷新文件列表
        </Button>
      )}
    </Modal>
  );
}

export default function UserExportMenu({
  query,
  account,
}: {
  query?: GridQuery;
  account: string;
}) {
  const { message } = App.useApp();
  const [exporting, setExporting] = useState(false);
  const [historyOpen, setHistoryOpen] = useState(false);

  async function handleExport(background = false) {
    if (!query || exporting) return;
    setExporting(true);
    try {
      const result = background
        ? await exportIdentityUserQuery(query, true)
        : await exportIdentityUserQuery(query);
      if (result.isQueued)
        message.info('导出任务已排队，生成后可从「历史导出」下载。');
      else message.success('导出文件已开始下载');
    } catch (cause) {
      if (cause instanceof InvalidEmployeeExportError)
        message.error(cause.message);
      else if (isNotFound(cause)) message.error('导出服务不可用，请稍后重试。');
    } finally {
      setExporting(false);
    }
  }

  return (
    <>
      <Space.Compact>
        <Button
          title="按当前筛选导出有权导出的员工"
          icon={<DownloadOutlined />}
          loading={exporting}
          disabled={!query}
          onClick={() => void handleExport()}
        >
          导出
        </Button>
        <Dropdown
          trigger={['click']}
          menu={{
            items: [
              {
                key: 'background',
                label: '后台导出',
                disabled: !query || exporting,
                onClick: () => void handleExport(true),
              },
              {
                key: 'history',
                label: '历史导出',
                onClick: () => setHistoryOpen(true),
              },
            ],
          }}
        >
          <Button aria-label="导出选项" icon={<DownOutlined />} />
        </Dropdown>
      </Space.Compact>
      {historyOpen && (
        <ExportHistory
          account={account}
          onClose={() => setHistoryOpen(false)}
        />
      )}
    </>
  );
}
