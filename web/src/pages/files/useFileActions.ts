import { useIntl } from '@umijs/max';
import { App } from 'antd';
import { useCallback, useRef, useState } from 'react';
import {
  deleteFile,
  getDownloadInfo,
  moveFile,
  renameFile,
} from '@/services/fileManagement';
import { parseAllowedExtensions } from './utils';

export type FileRow = API.FileInfoDto & { thumbnailUrl?: string };

export function useFileActions(canDownload: boolean) {
  const { message } = App.useApp();
  const intl = useIntl();
  const [previewSrc, setPreviewSrc] = useState<string | undefined>();
  const previewRequest = useRef(0);
  const closePreview = () => {
    previewRequest.current++;
    setPreviewSrc(undefined);
  };

  const handleDownload = useCallback(
    async (record: API.FileInfoDto) => {
      if (!record.id) return;
      try {
        const info = await getDownloadInfo(record.id);
        if (!info.downloadUrl) {
          message.error(
            intl.formatMessage({ id: 'pages.files.download.noUrl' }),
          );
          return;
        }
        window.open(info.downloadUrl, '_blank', 'noopener,noreferrer');
      } catch {
        message.error(
          intl.formatMessage({ id: 'pages.files.download.failed' }),
        );
      }
    },
    [intl, message],
  );

  const handlePreview = useCallback(
    async (record: FileRow) => {
      if (!record.id || !record.thumbnailUrl) return;
      const request = ++previewRequest.current;
      setPreviewSrc(record.thumbnailUrl);
      if (!canDownload) return;
      try {
        const info = await getDownloadInfo(record.id);
        // 外部约束：EasyAbp 5.x 返回的 downloadUrl 已含 token。修改风险：再次拼接会将参数绑定成数组，导致下载校验失败。
        if (request === previewRequest.current && info.downloadUrl) {
          setPreviewSrc(info.downloadUrl);
        }
      } catch {}
    },
    [canDownload],
  );

  const handleRename = useCallback(
    async (record: API.FileInfoDto, fileName: string) => {
      if (!record.id) return;
      await renameFile(record.id, fileName);
      message.success(intl.formatMessage({ id: 'pages.files.rename.success' }));
    },
    [intl, message],
  );

  const handleDelete = useCallback(
    async (record: API.FileInfoDto) => {
      if (!record.id) return;
      await deleteFile(record.id);
      message.success(intl.formatMessage({ id: 'pages.files.delete.success' }));
    },
    [intl, message],
  );

  const handleMove = useCallback(
    async (
      record: API.FileInfoDto,
      newParentId: string | undefined,
      newFileName: string,
    ) => {
      if (!record.id) return;
      await moveFile(record.id, newParentId, newFileName);
      message.success(intl.formatMessage({ id: 'pages.files.move.success' }));
    },
    [intl, message],
  );

  const buildBeforeUpload = useCallback(
    (config?: API.PublicFileContainerConfiguration) =>
      (file: File): boolean => {
        if (
          config?.maxByteSizeForEachFile &&
          file.size > config.maxByteSizeForEachFile
        ) {
          const mb = (config.maxByteSizeForEachFile / 1024 / 1024).toFixed(1);
          message.error(
            intl.formatMessage({ id: 'pages.files.upload.tooLarge' }, { mb }),
          );
          return false;
        }
        if (config?.allowOnlyConfiguredFileExtensions) {
          const allowed = parseAllowedExtensions(config);
          const dot = file.name.lastIndexOf('.');
          const ext = dot >= 0 ? file.name.slice(dot).toLowerCase() : '';
          if (allowed.length > 0 && !allowed.includes(ext)) {
            message.error(
              intl.formatMessage(
                { id: 'pages.files.upload.extNotAllowed' },
                {
                  ext:
                    ext ||
                    intl.formatMessage({
                      id: 'pages.files.upload.noExtension',
                    }),
                  allowed: allowed.join(' '),
                },
              ),
            );
            return false;
          }
        }
        return true;
      },
    [intl, message],
  );

  return {
    previewSrc,
    closePreview,
    handleDownload,
    handlePreview,
    handleRename,
    handleDelete,
    handleMove,
    buildBeforeUpload,
  };
}
