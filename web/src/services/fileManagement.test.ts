import { beforeEach, describe, expect, it, vi } from 'vitest';
import {
  createDirectory,
  deleteFile,
  getDownloadInfo,
  getFileConfiguration,
  getFileList,
  moveFile,
  renameFile,
  uploadFile,
} from './fileManagement';

const request = vi.hoisted(() => vi.fn());
vi.mock('@umijs/max', () => ({ request }));

const endpoint = '/api/file-management/file';

describe('文件管理请求', () => {
  beforeEach(() => {
    request.mockReset();
  });

  it('目录树懒加载只请求目标目录的子目录', async () => {
    const page = { items: [{ id: 'child' }], totalCount: 1 };
    request.mockResolvedValueOnce(page);
    expect(
      await getFileList({ parentId: 'folder', directoryOnly: true }),
    ).toEqual(page);
    expect(request).toHaveBeenCalledExactlyOnceWith(endpoint, {
      method: 'GET',
      params: {
        FileContainerName: 'admin',
        DirectoryOnly: true,
        ParentId: 'folder',
      },
    });
  });

  it('根目录查询保留零偏移、显式 false 和带特殊字符的筛选值', async () => {
    await getFileList({
      directoryOnly: false,
      filter: '表 + #1',
      sorting: 'FileName desc',
      skipCount: 0,
      maxResultCount: 30,
    });
    expect(request).toHaveBeenCalledExactlyOnceWith(endpoint, {
      method: 'GET',
      params: {
        FileContainerName: 'admin',
        DirectoryOnly: false,
        Filter: '表 + #1',
        Sorting: 'FileName desc',
        SkipCount: 0,
        MaxResultCount: 30,
      },
    });
  });

  it('公开配置接口用小写开头的容器参数', async () => {
    await getFileConfiguration();
    expect(request).toHaveBeenCalledExactlyOnceWith(
      `${endpoint}/configuration`,
      {
        method: 'GET',
        params: { fileContainerName: 'admin' },
      },
    );
  });

  describe.each([
    ['根目录', undefined],
    ['子目录', 'folder'],
  ] as const)('%s', (_, parentId) => {
    it('上传原文件且由浏览器生成 multipart 边界', async () => {
      const file = new File(['正文'], '财务 #1.txt', { type: 'text/plain' });
      await uploadFile(file, parentId);
      expect(request).toHaveBeenCalledExactlyOnceWith(endpoint, {
        method: 'POST',
        requestType: 'form',
        data: expect.any(FormData),
      });
      const data: FormData = request.mock.calls[0][1].data;
      expect(data.getAll('File')).toEqual([file]);
      expect(data.get('FileContainerName')).toBe('admin');
      expect(data.get('FileType')).toBe('2');
      expect(data.get('GenerateUniqueFileName')).toBe('false');
      expect(data.get('ParentId')).toBe(parentId ?? null);
    });

    it('创建目录只提交 JSON 元数据', async () => {
      await createDirectory('新目录', parentId);
      expect(request).toHaveBeenCalledExactlyOnceWith(
        `${endpoint}/with-bytes`,
        {
          method: 'POST',
          headers: { 'Content-Type': 'application/json' },
          data: {
            fileContainerName: 'admin',
            parentId,
            fileName: '新目录',
            fileType: 1,
          },
        },
      );
    });

    it('移动时提交目标目录和原文件名', async () => {
      await moveFile('item', parentId, '原名.txt');
      expect(request).toHaveBeenCalledExactlyOnceWith(`${endpoint}/item/move`, {
        method: 'PUT',
        headers: { 'Content-Type': 'application/json' },
        data: { newParentId: parentId, newFileName: '原名.txt' },
      });
    });
  });

  it('重命名不覆盖目录', async () => {
    await renameFile('item', '新名.txt');
    expect(request).toHaveBeenCalledExactlyOnceWith(`${endpoint}/item/info`, {
      method: 'PUT',
      headers: { 'Content-Type': 'application/json' },
      data: { fileName: '新名.txt' },
    });
  });

  it('获取下载凭据时不直接下载文件', async () => {
    const download = { downloadUrl: '/signed?token=abc%2B', token: 'abc+' };
    request.mockResolvedValueOnce(download);
    expect(await getDownloadInfo('file')).toEqual(download);
    expect(request).toHaveBeenCalledExactlyOnceWith(
      `${endpoint}/file/download-info`,
      { method: 'GET' },
    );
  });

  it('删除失败原样传给调用方，不自动重试', async () => {
    const denied = { response: { status: 403 } };
    request.mockRejectedValueOnce(denied);
    await expect(deleteFile('item')).rejects.toBe(denied);
    expect(request).toHaveBeenCalledExactlyOnceWith(`${endpoint}/item`, {
      method: 'DELETE',
    });
  });
});
