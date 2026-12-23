import { useIntl } from '@umijs/max';
import {
  App,
  Button,
  DatePicker,
  Form,
  InputNumber,
  Modal,
  Popconfirm,
  Space,
  Table,
  type TableColumnsType,
  Typography,
} from 'antd';
import dayjs, { type Dayjs } from 'dayjs';
import type React from 'react';
import { useCallback, useEffect, useState } from 'react';
import {
  createFileShare,
  deleteFileShare,
  type FileShareLinkDto,
  getAnonymousShareUrl,
  getFileShares,
} from '@/abp/fileShare';
import { localSorter } from '@/components/table/localValues';
import { useLocalRows } from '@/components/table/useLocalRows';

const MAX_EXPIRE_DAYS = 30;

type ShareFormValues = {
  expireTime: Dayjs;
  maxDownloads?: number;
};

const ShareAction: React.FC<{
  file: API.FileInfoDto;
  onShared?: () => void;
}> = ({ file, onShared }) => {
  const intl = useIntl();
  const { message, modal } = App.useApp();
  const [open, setOpen] = useState(false);
  const [form] = Form.useForm<ShareFormValues>();
  const [submitting, setSubmitting] = useState(false);
  const [shares, setShares] = useState<FileShareLinkDto[]>([]);

  const loadShares = useCallback(async () => {
    if (!file.id) return;
    try {
      const res = await getFileShares(file.id);
      setShares(res.items || []);
    } catch {
      message.error(intl.formatMessage({ id: 'pages.files.share.loadFailed' }));
    }
  }, [file.id, intl, message]);

  useEffect(() => {
    if (open) {
      form.setFieldsValue({
        expireTime: dayjs().add(7, 'day'),
        maxDownloads: undefined,
      });
      loadShares();
    }
  }, [open, form, loadShares]);

  const handleSubmit = useCallback(async () => {
    if (!file.id) return;
    let values: ShareFormValues;
    try {
      values = await form.validateFields();
    } catch {
      return;
    }
    setSubmitting(true);
    try {
      const share = await createFileShare({
        fileId: file.id,
        isPublic: true,
        expireTime: values.expireTime.toISOString(),
        maxDownloads: values.maxDownloads ?? undefined,
      });
      const url = getAnonymousShareUrl(share.downloadUrl);
      try {
        await navigator.clipboard.writeText(url);
        message.success(
          intl.formatMessage({ id: 'pages.files.share.copied' }, { url }),
        );
      } catch {
        modal.success({
          content: url,
          title: intl.formatMessage({
            id: 'pages.files.share.copyFallbackTitle',
          }),
        });
      }
      await loadShares();
      onShared?.();
    } catch {} finally {
      setSubmitting(false);
    }
  }, [file.id, form, intl, loadShares, message, modal, onShared]);

  const handleRevoke = useCallback(
    async (id: string) => {
      try {
        await deleteFileShare(id);
        message.success(
          intl.formatMessage({ id: 'pages.files.share.revoked' }),
        );
        await loadShares();
      } catch {
      }
    },
    [intl, loadShares, message],
  );

  const disabledDate = useCallback((current: Dayjs) => {
    return (
      current.isBefore(dayjs().endOf('day')) ||
      current.isAfter(dayjs().add(MAX_EXPIRE_DAYS, 'day').endOf('day'))
    );
  }, []);

  const shareColumns: TableColumnsType<FileShareLinkDto> = [
    {
      sorter: localSorter('expireTime', 'date'),
      title: intl.formatMessage({
        id: 'pages.files.share.expiresAt',
      }),
      dataIndex: 'expireTime',
      render: (value: string) => dayjs(value).format('YYYY-MM-DD HH:mm'),
    },
    {
      sorter: localSorter('downloadCount', 'number'),
      title: intl.formatMessage({
        id: 'pages.files.share.downloads',
      }),
      dataIndex: 'downloadCount',
      width: 110,
      render: (_, record) =>
        record.maxDownloads == null
          ? intl.formatMessage(
              { id: 'pages.files.share.downloadsCount' },
              { count: record.downloadCount },
            )
          : intl.formatMessage(
              { id: 'pages.files.share.downloadsCountWithMax' },
              {
                count: record.downloadCount,
                max: record.maxDownloads,
              },
            ),
    },
    {
      title: intl.formatMessage({
        id: 'pages.files.columns.actions',
      }),
      width: 90,
      render: (_, record) => (
        <Popconfirm
          title={intl.formatMessage({
            id: 'pages.files.share.revokeConfirm',
          })}
          onConfirm={() => handleRevoke(record.id)}
        >
          <Button type="link" size="small" style={{ paddingInline: 0 }} danger>
            {intl.formatMessage({ id: 'pages.files.share.revoke' })}
          </Button>
        </Popconfirm>
      ),
    },
  ];
  const shareGrid = useLocalRows<FileShareLinkDto>(shares, {
    name: '文件分享',
    keywordFields: ['downloadCount', 'expireTime'],
    recordId: file.id,
  });

  return (
    <>
      <Button type="link" size="small" onClick={() => setOpen(true)}>
        {intl.formatMessage({ id: 'pages.files.actions.share' })}
      </Button>
      <Modal
        title={intl.formatMessage(
          { id: 'pages.files.share.title' },
          { name: file.fileName },
        )}
        open={open}
        onCancel={() => setOpen(false)}
        destroyOnHidden
        footer={null}
        width={560}
      >
        <Form form={form} layout="vertical" onFinish={handleSubmit}>
          <Space align="start" style={{ display: 'flex' }} size="middle">
            <Form.Item
              name="expireTime"
              label={intl.formatMessage({ id: 'pages.files.share.expireTime' })}
              rules={[
                { required: true },
                {
                  validator: (_, value?: Dayjs) =>
                    value?.isAfter(dayjs().add(MAX_EXPIRE_DAYS, 'day'))
                      ? Promise.reject(
                          new Error(
                            intl.formatMessage({
                              id: 'pages.files.share.expireTooFar',
                            }),
                          ),
                        )
                      : Promise.resolve(),
                },
              ]}
              style={{ flex: 1 }}
            >
              <DatePicker
                showTime
                disabledDate={disabledDate}
                style={{ width: '100%' }}
              />
            </Form.Item>
            <Form.Item
              name="maxDownloads"
              label={intl.formatMessage({
                id: 'pages.files.share.maxDownloads',
              })}
              extra={intl.formatMessage({
                id: 'pages.files.share.maxDownloadsHint',
              })}
              style={{ flex: 1 }}
            >
              <InputNumber min={1} precision={0} style={{ width: '100%' }} />
            </Form.Item>
          </Space>
          <Button type="primary" htmlType="submit" loading={submitting}>
            {intl.formatMessage({ id: 'pages.files.share.create' })}
          </Button>
        </Form>

        {shares.length > 0 && (
          <>
            <Typography.Title level={5} style={{ marginTop: 16 }}>
              {intl.formatMessage({ id: 'pages.files.share.existing' })}
            </Typography.Title>

            <div className="admin-table-toolbar">{shareGrid.searchBox}</div>
            <Table<FileShareLinkDto>
              size="middle"
              scroll={{ x: 'max-content' }}
              aria-label="文件分享"
              rowKey="id"
              columns={shareColumns}
              dataSource={shareGrid.dataSource}
              pagination={false}
            />
          </>
        )}
      </Modal>
    </>
  );
};

export default ShareAction;
