import { UploadOutlined } from '@ant-design/icons';
import {
  ModalForm,
  PageContainer,
  ProCard,
  ProFormText,
  ProTable,
} from '@ant-design/pro-components';
import { useAccess, useIntl } from '@umijs/max';
import { App, Button, Flex, Image, Upload } from 'antd';
import type React from 'react';
import { useCallback, useEffect, useState } from 'react';
import { queryFiles } from '@/abp/imaging';
import { listDefaults, useProQuery } from '@/components/table/useProQuery';

import {
  createDirectory,
  FILE_CONTAINER_NAME,
  FileType,
  getFileConfiguration,
  uploadFile,
} from '@/services/fileManagement';
import DirectoryTreePanel from './DirectoryTreePanel';
import MoveModal from './MoveModal';
import { type FileRow, useFileActions } from './useFileActions';
import { useFileColumns } from './useFileColumns';

const FilesPage: React.FC = () => {
  const access = useAccess();
  const intl = useIntl();
  const { message } = App.useApp();

  const [choosingDirectory, setChoosingDirectory] = useState(false);
  const [currentDirId, setCurrentDirId] = useState<string | undefined>();
  const [currentDirName, setCurrentDirName] = useState<string>(
    intl.formatMessage({ id: 'pages.files.rootDir' }),
  );
  const [config, setConfig] = useState<API.PublicFileContainerConfiguration>();
  const [moveTarget, setMoveTarget] = useState<API.FileInfoDto>();
  const [treeVersion, setTreeVersion] = useState(0);
  const canCreate = !!access.canCreateFile;
  const canDownload = !!access.canGetFileDownloadInfo;

  const {
    previewSrc,
    closePreview,
    handleDownload,
    handlePreview,
    handleRename,
    handleDelete,
    handleMove,
    buildBeforeUpload,
  } = useFileActions(canDownload);

  useEffect(() => {
    if (!canCreate) return;
    getFileConfiguration()
      .then(setConfig)
      .catch(() => undefined);
  }, [canCreate]);

  const reload = useCallback(() => {
    grid.refresh();
  }, []);

  const columns = useFileColumns({
    canDownload,
    canUpdate: !!access.canUpdateFile,
    canMove: !!access.canMoveFile,
    canDelete: !!access.canDeleteFile,
    onDownload: handleDownload,
    onPreview: handlePreview,
    onRename: async (record, name) => {
      await handleRename(record, name);
      if (record.fileType === FileType.Directory) setTreeVersion((v) => v + 1);
    },
    onDelete: async (record) => {
      await handleDelete(record);
      if (record.fileType === FileType.Directory) setTreeVersion((v) => v + 1);
    },
    onMove: setMoveTarget,
    onReload: reload,
    onEnterDirectory: (record) => {
      setCurrentDirId(record.id);
      setCurrentDirName(
        [currentDirId && currentDirName, record.fileName]
          .filter(Boolean)
          .join(' / '),
      );
    },
  });

  const grid = useProQuery<FileRow>(
    (input, signal) =>
      queryFiles(FILE_CONTAINER_NAME, currentDirId, input, signal),
    {
      name: '文件',
      remember: true,
      columns,
      kinds: {
        fileType: 'number',
        subFilesQuantity: 'number',
        byteSize: 'number',
      },
      recordId: currentDirId,
    },
  );

  return (
    <PageContainer>
      <div className="admin-directory">
        <div data-inactive={!choosingDirectory}>
          <Button
            className="directory-switch"
            onClick={() => setChoosingDirectory(false)}
          >
            返回文件列表
          </Button>
          <ProCard
            title={intl.formatMessage({ id: 'pages.files.tree.title' })}
            headerBordered
          >
            <DirectoryTreePanel
              key={treeVersion}
              currentDirId={currentDirId}
              onSelect={(dirId, dirName) => {
                setCurrentDirId(dirId);
                setCurrentDirName(dirName);
                setChoosingDirectory(false);
              }}
            />
          </ProCard>
        </div>
        <div data-inactive={choosingDirectory}>
          <Button
            className="directory-switch"
            onClick={() => setChoosingDirectory(true)}
          >
            切换目录
          </Button>
          <ProCard
            title={intl.formatMessage(
              { id: 'pages.files.currentLocation' },
              { name: currentDirName },
            )}
            headerBordered
          >
            <div className="admin-table-toolbar">
              {grid.searchBox}
              {canCreate && (
                <Flex gap={8} wrap>
                  <ModalForm
                    title={intl.formatMessage({
                      id: 'pages.files.toolbar.newDirectory',
                    })}
                    trigger={
                      <Button>
                        {intl.formatMessage({
                          id: 'pages.files.toolbar.newDirectory',
                        })}
                      </Button>
                    }
                    modalProps={{ destroyOnHidden: true }}
                    width={420}
                    onFinish={async (values: { name?: string }) => {
                      const dirName = values.name?.trim();
                      if (!dirName) {
                        return false;
                      }
                      await createDirectory(dirName, currentDirId);
                      setTreeVersion((v) => v + 1);
                      message.success(
                        intl.formatMessage({
                          id: 'pages.files.toolbar.directoryCreated',
                        }),
                      );
                      reload();
                      return true;
                    }}
                  >
                    <ProFormText
                      name="name"
                      label={intl.formatMessage({
                        id: 'pages.files.toolbar.directoryName',
                      })}
                      rules={[
                        {
                          required: true,
                          message: intl.formatMessage({
                            id: 'pages.files.toolbar.directoryNameRequired',
                          }),
                        },
                      ]}
                    />
                  </ModalForm>
                  <Upload
                    showUploadList={false}
                    beforeUpload={buildBeforeUpload(config)}
                    customRequest={async ({ file, onSuccess, onError }) => {
                      try {
                        await uploadFile(file as File, currentDirId);
                        message.success(
                          intl.formatMessage({
                            id: 'pages.files.upload.success',
                          }),
                        );
                        reload();
                        onSuccess?.({});
                      } catch (error) {
                        message.error(
                          intl.formatMessage({
                            id: 'pages.files.upload.failed',
                          }),
                        );
                        onError?.(error as Error);
                      }
                    }}
                  >
                    <Button type="primary" icon={<UploadOutlined />}>
                      {intl.formatMessage({ id: 'pages.files.toolbar.upload' })}
                    </Button>
                  </Upload>
                </Flex>
              )}
            </div>
            <ProTable<FileRow>
              key={currentDirId}
              {...listDefaults}
              aria-label="文件"
              rowKey="id"
              columns={columns}
              pagination={{ ...listDefaults.pagination, defaultPageSize: 10 }}
              {...grid.queryProps}
            />
          </ProCard>
        </div>
      </div>

      <MoveModal
        target={moveTarget}
        onClose={() => setMoveTarget(undefined)}
        onMove={async (record, parentId, fileName) => {
          await handleMove(record, parentId, fileName);
          if (record.fileType === FileType.Directory)
            setTreeVersion((v) => v + 1);
        }}
        onMoved={reload}
      />

      <Image
        alt="文件原图预览"
        style={{ display: 'none' }}
        preview={{
          open: previewSrc !== undefined,
          src: previewSrc,
          onOpenChange: (open) => {
            if (!open) closePreview();
          },
        }}
      />
    </PageContainer>
  );
};

export default FilesPage;
