import { FolderOutlined } from '@ant-design/icons';
import type { ProColumns } from '@ant-design/pro-components';
import { useIntl } from '@umijs/max';
import { Button, Popconfirm, Space, Typography } from 'antd';
import type React from 'react';
import RowActions from '@/components/table/RowActions';
import { FileType } from '@/services/fileManagement';
import FileThumbnailCell from './FileThumbnailCell';
import RenameAction from './RenameAction';
import ShareAction from './ShareAction';
import type { FileRow } from './useFileActions';
import { formatByteSize } from './utils';

export type FileColumnsContext = {
  canDownload: boolean;
  canUpdate: boolean;
  canMove: boolean;
  canDelete: boolean;
  onDownload: (record: API.FileInfoDto) => void;
  onPreview: (record: FileRow) => void;
  onRename: (file: API.FileInfoDto, fileName: string) => Promise<void>;
  onDelete: (record: API.FileInfoDto) => Promise<void>;
  onMove: (record: API.FileInfoDto) => void;
  onReload: () => void;
  onEnterDirectory: (record: API.FileInfoDto) => void;
};

export function useFileColumns(ctx: FileColumnsContext): ProColumns<FileRow>[] {
  const intl = useIntl();
  const {
    canDownload,
    canUpdate,
    canMove,
    canDelete,
    onDownload,
    onPreview,
    onRename,
    onDelete,
    onMove,
    onReload,
    onEnterDirectory,
  } = ctx;

  return [
    {
      title: intl.formatMessage({ id: 'pages.files.columns.preview' }),
      dataIndex: 'thumbnailUrl',
      search: false,
      width: 64,
      render: (_, record) =>
        record.fileType === FileType.Directory ? null : (
          <FileThumbnailCell
            thumbnailUrl={record.thumbnailUrl}
            fileName={record.fileName}
            onPreview={() => onPreview(record)}
          />
        ),
    },
    {
      title: intl.formatMessage({ id: 'pages.files.columns.name' }),
      dataIndex: 'fileName',
      sorter: true,
      render: (_, record) =>
        record.fileType === FileType.Directory ? (
          <Space>
            <FolderOutlined />
            <Button
              type="link"
              size="small"
              onClick={() => onEnterDirectory(record)}
            >
              {record.fileName}
            </Button>
            {canMove && record.id && (
              <Typography.Text
                copyable={{
                  text: record.id,
                  tooltips: [
                    intl.formatMessage({ id: 'pages.files.move.targetDirId' }),
                    true,
                  ],
                }}
              />
            )}
          </Space>
        ) : (
          record.fileName
        ),
    },
    {
      title: intl.formatMessage({ id: 'pages.files.columns.type' }),
      dataIndex: 'fileType',
      sorter: true,
      width: 90,
      render: (_, record) =>
        record.fileType === FileType.Directory
          ? intl.formatMessage({ id: 'pages.files.type.directory' })
          : record.mimeType ||
            intl.formatMessage({ id: 'pages.files.type.file' }),
    },
    {
      title: intl.formatMessage({ id: 'pages.files.columns.size' }),
      dataIndex: 'byteSize',
      sorter: true,
      width: 110,
      render: (_, record) =>
        record.fileType === FileType.Directory
          ? '-'
          : formatByteSize(record.byteSize),
    },
    {
      title: intl.formatMessage({ id: 'pages.files.columns.subFiles' }),
      dataIndex: 'subFilesQuantity',
      sorter: true,
      width: 70,
      render: (_, record) =>
        record.fileType === FileType.Directory
          ? (record.subFilesQuantity ?? 0)
          : '-',
    },
    {
      title: intl.formatMessage({ id: 'pages.files.columns.creationTime' }),
      dataIndex: 'creationTime',
      sorter: true,
      valueType: 'dateTime',
      width: 170,
    },
    {
      title: intl.formatMessage({ id: 'pages.files.columns.actions' }),
      valueType: 'option',
      fixed: 'right',
      width: 174,
      render: (_, record) => {
        const ops: React.ReactNode[] = [];
        if (record.fileType !== FileType.Directory && canDownload) {
          ops.push(
            <Button
              type="link"
              size="small"
              key="download"
              onClick={() => onDownload(record)}
            >
              {intl.formatMessage({ id: 'pages.files.actions.download' })}
            </Button>,
            <ShareAction key="share" file={record} onShared={onReload} />,
          );
        }
        if (canUpdate) {
          ops.push(
            <RenameAction
              key="rename"
              file={record}
              onRenamed={onReload}
              onRename={onRename}
            />,
          );
        }
        if (canMove) {
          ops.push(
            <Button
              type="link"
              size="small"
              key="move"
              onClick={() => onMove(record)}
            >
              {intl.formatMessage({ id: 'pages.files.actions.move' })}
            </Button>,
          );
        }
        if (canDelete) {
          ops.push(
            <Popconfirm
              key="delete"
              title={intl.formatMessage(
                {
                  id:
                    record.fileType === FileType.Directory
                      ? 'pages.files.delete.confirmDir'
                      : 'pages.files.delete.confirmFile',
                },
                { name: record.fileName },
              )}
              onConfirm={() => onDelete(record).then(onReload)}
            >
              <Button type="link" size="small" danger>
                {intl.formatMessage({ id: 'pages.files.actions.delete' })}
              </Button>
            </Popconfirm>,
          );
        }
        return <RowActions name={record.fileName ?? ''}>{ops}</RowActions>;
      },
    },
  ];
}
