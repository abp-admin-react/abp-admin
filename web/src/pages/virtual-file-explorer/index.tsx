import {
  PageContainer,
  ProCard,
  type ProColumns,
  ProDescriptions,
  ProTable,
} from '@ant-design/pro-components';
import { App, Breadcrumb, Button, Drawer, Typography } from 'antd';
import type React from 'react';
import { useCallback, useState } from 'react';
import type { GridQuery } from '@/abp/gridQuery';
import {
  getVirtualFileContent,
  queryVirtualFiles,
  type VirtualFileContentDto,
  type VirtualFileItemDto,
} from '@/abp/virtualFileExplorer';
import { listDefaults, useProQuery } from '@/components/table/useProQuery';

const VirtualFileExplorerPage: React.FC = () => {
  const { message } = App.useApp();
  const [path, setPath] = useState('/');
  const parentPath =
    path === '/' ? undefined : path.slice(0, path.lastIndexOf('/')) || '/';
  const [preview, setPreview] = useState<VirtualFileContentDto>();
  const query = useCallback(
    (input: GridQuery, signal: AbortSignal) =>
      queryVirtualFiles(path, input, signal),
    [path],
  );
  const columns: ProColumns<VirtualFileItemDto>[] = [
    {
      dataIndex: 'name',
      sorter: true,
      title: '名称',
      minWidth: 210,

      render: (_, data) =>
        data?.isDirectory ? (
          <Button type="link" onClick={() => setPath(data.path)}>
            {data.name}/
          </Button>
        ) : (
          data?.name
        ),
    },
    {
      dataIndex: 'isDirectory',
      sorter: true,
      title: '类型',
      render: (_, row) => (row.isDirectory ? '目录' : '文件'),
    },
    { dataIndex: 'length', sorter: true, title: '大小' },
    {
      key: 'actions',
      fixed: 'right',
      title: '操作',
      width: 110,
      render: (_, data) =>
        data ? (
          <Button
            type="link"
            onClick={async () => {
              if (data.isDirectory) {
                setPath(data.path);
                return;
              }
              const content = await getVirtualFileContent(data.path);
              setPreview(content);
              if (content.isBinary) message.info('二进制文件，仅显示元数据');
            }}
          >
            {data.isDirectory ? '打开' : '预览'}
          </Button>
        ) : null,
    },
  ];
  const { queryProps, searchBox } = useProQuery(query, {
    recordId: path,
    columns,
    name: '当前目录',
    remember: true,
    search: { placeholder: '搜索当前目录的名称或路径' },
    kinds: { isDirectory: 'boolean', length: 'number' },
    choices: { isDirectory: { true: '目录', false: '文件' } },
  });
  const crumbs = path
    .split('/')
    .filter(Boolean)
    .reduce<{ title: string; href: string }[]>((items, part) => {
      const href = `${items.at(-1)?.href || ''}/${part}`.replace(/\/+/g, '/');
      items.push({
        title: part,
        href: href.startsWith('/') ? href : `/${href}`,
      });
      return items;
    }, []);

  return (
    <PageContainer>
      <ProCard>
        <Breadcrumb
          items={[
            {
              title: (
                <Button
                  type="link"
                  size="small"
                  style={{ paddingInline: 0 }}
                  onClick={() => setPath('/')}
                >
                  根目录
                </Button>
              ),
            },
            ...crumbs.map((item, index) => ({
              title:
                index === crumbs.length - 1 ? (
                  item.title
                ) : (
                  <Button
                    type="link"
                    size="small"
                    style={{ paddingInline: 0 }}
                    onClick={() => setPath(item.href)}
                  >
                    {item.title}
                  </Button>
                ),
            })),
          ]}
        />
        {parentPath ? (
          <Button type="link" onClick={() => setPath(parentPath)}>
            返回上级
          </Button>
        ) : null}
        <div style={{ marginBlock: 12 }}>{searchBox}</div>
        <ProTable<VirtualFileItemDto>
          rowKey="path"
          aria-label="当前目录"
          {...listDefaults}
          columns={columns}
          key={path}
          {...queryProps}
        />
      </ProCard>
      <Drawer
        title={preview?.name}
        open={!!preview}
        size={720}
        destroyOnHidden
        onClose={() => setPreview(undefined)}
      >
        <ProDescriptions
          column={1}
          bordered
          dataSource={preview}
          columns={[
            { title: '路径', dataIndex: 'path' },
            { title: '大小', dataIndex: 'length' },
            {
              title: '内容',
              dataIndex: 'content',
              render: (_, record) => {
                if (record.isBinary) {
                  return (
                    <Typography.Text type="secondary">
                      二进制文件不可预览
                    </Typography.Text>
                  );
                }
                if (record.truncated) {
                  return (
                    <Typography.Text type="secondary">
                      文件过大，已跳过预览
                    </Typography.Text>
                  );
                }
                return (
                  <Typography.Paragraph copyable>
                    <Typography.Text code>
                      {record.content || ''}
                    </Typography.Text>
                  </Typography.Paragraph>
                );
              },
            },
          ]}
        />
      </Drawer>
    </PageContainer>
  );
};

export default VirtualFileExplorerPage;
