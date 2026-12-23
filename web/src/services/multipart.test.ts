// @vitest-environment node
import { beforeEach, expect, it, vi } from 'vitest';
import {
  postApiFileManagementFile,
  postApiFileManagementFileMany,
  postApiFileManagementFileManyWithStream,
  postApiFileManagementFileWithStream,
} from './abpadmin/file';
import { postApiAppProfileAvatarUpload } from './abpadmin/profileAvatar';

const request = vi.hoisted(() => vi.fn());
vi.mock('@umijs/max', () => ({ request }));

const primary = new File(['abc'], 'primary.txt');
const secondary = new File(['xyz'], 'second.txt');
const files = [primary, secondary];
const container = { FileContainerName: 'admin' };

beforeEach(() => {
  request.mockClear();
});

function upload(path: string): FormData {
  expect(request).toHaveBeenCalledExactlyOnceWith(
    path,
    expect.objectContaining({ method: 'POST', requestType: 'form' }),
  );
  return request.mock.calls[0][1].data;
}

it('单文件在容器字段之前传送，布尔值和对象不丢失类型信息', async () => {
  const properties = { description: '测试', rank: 0 };
  await postApiFileManagementFile(
    {
      ...container,
      GenerateUniqueFileName: false,
      ExtraProperties: properties,
    },
    primary,
  );
  const form = upload('/api/file-management/file');
  expect([...form.keys()]).toEqual([
    'File',
    'FileContainerName',
    'GenerateUniqueFileName',
    'ExtraProperties',
  ]);
  expect(form.get('File')).toBe(primary);
  expect(form.get('FileContainerName')).toBe('admin');
  expect(form.get('GenerateUniqueFileName')).toBe('false');
  const metadata = form.get('ExtraProperties') as File;
  expect(metadata.type).toBe('application/json');
  expect(JSON.parse(await metadata.text())).toEqual(properties);
});

it('批量上传保留重复键和文件顺序', async () => {
  await postApiFileManagementFileMany(container, files);
  expect(upload('/api/file-management/file/many').getAll('Files')).toEqual(
    files,
  );
});

it('流式上传独立传送 Content 和展开后的查询参数', async () => {
  await postApiFileManagementFileWithStream(
    { ...container, ExtraProperties: { bucket: 'avatar' } },
    {},
    primary,
  );
  expect(upload('/api/file-management/file/with-stream').get('Content')).toBe(
    primary,
  );
  expect(request.mock.calls[0][1].params).toEqual({
    ...container,
    bucket: 'avatar',
    ExtraProperties: undefined,
  });
});

it('批量流式上传按 FileContents 传送，元数据数组保留空槽语义', async () => {
  await postApiFileManagementFileManyWithStream(
    container,
    { tags: ['a', false, 0, 'b'], disabled: null, missing: undefined },
    files,
  );
  const form = upload('/api/file-management/file/many/with-stream');
  expect(form.getAll('FileContents')).toEqual(files);
  expect(form.getAll('tags')).toEqual(['a', '', '', 'b']);
  expect(form.has('disabled')).toBe(false);
  expect(form.has('missing')).toBe(false);
});

it('头像文件及正文中的 File 不做 JSON 转换', async () => {
  await postApiAppProfileAvatarUpload({ preview: secondary }, primary);
  const form = upload('/api/app/profile-avatar/upload');
  expect(form.get('File')).toBe(primary);
  expect(form.get('preview')).toBe(secondary);
});

it('无文件时只传送正文', async () => {
  await postApiFileManagementFile(container);
  expect([...upload('/api/file-management/file').keys()]).toEqual([
    'FileContainerName',
  ]);
});
