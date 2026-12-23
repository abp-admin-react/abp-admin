import { PageContainer } from '@ant-design/pro-components';
import { useAccess } from '@umijs/max';
import {
  Alert,
  Button,
  Card,
  Col,
  Descriptions,
  Progress,
  Row,
  Statistic,
  Tag,
  Typography,
} from 'antd';
import type React from 'react';
import { useCallback, useEffect, useState } from 'react';
import { getServerMonitor, type ServerMonitorDto } from '@/abp/proModules';
import { formatBytes } from '@/utils/format';

const formatDuration = (seconds: number): string => {
  const days = Math.floor(seconds / 86400);
  const hours = Math.floor((seconds % 86400) / 3600);
  const minutes = Math.floor((seconds % 3600) / 60);
  const parts: string[] = [];
  if (days > 0) parts.push(`${days} 天`);
  if (hours > 0) parts.push(`${hours} 小时`);
  parts.push(`${minutes} 分钟`);
  return parts.join(' ');
};

const ServerMonitorPage: React.FC = () => {
  const access = useAccess();
  const [info, setInfo] = useState<ServerMonitorDto>();
  const [loading, setLoading] = useState(true);
  const [failed, setFailed] = useState(false);

  const canView = access.canViewServerMonitor;

  const load = useCallback(async () => {
    setLoading(true);
    try {
      setInfo(await getServerMonitor());
      setFailed(false);
    } catch {
      setFailed(true);
    } finally {
      setLoading(false);
    }
  }, []);

  useEffect(() => {
    if (canView) {
      load();
    }
  }, [canView, load]);

  if (!canView) {
    return (
      <PageContainer>
        <Card>无权限查看服务监控。</Card>
      </PageContainer>
    );
  }

  const sample = (
    <Button type="primary" loading={loading} onClick={load}>
      {failed ? '重试采样' : '重新采样'}
    </Button>
  );
  if (failed && !info) {
    return (
      <PageContainer>
        <Alert
          type="error"
          showIcon
          title="加载服务器信息失败"
          action={sample}
        />
      </PageContainer>
    );
  }

  const cpuPercent = info?.processCpuUsagePercent;
  const workingSet =
    info && info.gcTotalMemoryLimitBytes > 0
      ? (info.workingSetBytes / info.gcTotalMemoryLimitBytes) * 100
      : 0;

  return (
    <PageContainer>
      <Row gutter={[16, 16]}>
        <Col span={24}>
          <Card title="机器 / 运行时" loading={!info} extra={sample}>
            {failed && (
              <Alert
                type="error"
                showIcon
                title="采样失败，当前显示上次成功的数据"
              />
            )}
            {info && (
              <Descriptions column={{ xs: 1, sm: 2, md: 3 }} size="small">
                <Descriptions.Item label="机器名">
                  {info.machineName}
                </Descriptions.Item>
                <Descriptions.Item label="操作系统">
                  {info.osDescription}（{info.osArchitecture}）
                </Descriptions.Item>
                <Descriptions.Item label="进程架构">
                  {info.processArchitecture}
                </Descriptions.Item>
                <Descriptions.Item label="CPU 逻辑核心">
                  {info.processorCount}
                </Descriptions.Item>
                <Descriptions.Item label=".NET 版本">
                  {info.dotNetVersion}
                </Descriptions.Item>
                <Descriptions.Item label="GC 模式">
                  {info.isServerGc ? (
                    <Tag color="blue">Server GC</Tag>
                  ) : (
                    <Tag>Workstation GC</Tag>
                  )}
                </Descriptions.Item>
                <Descriptions.Item label="启动时间 (UTC)">
                  {new Date(info.processStartTimeUtc).toLocaleString()}
                </Descriptions.Item>
                <Descriptions.Item label="已运行">
                  {formatDuration(info.uptimeSeconds)}
                </Descriptions.Item>
              </Descriptions>
            )}
          </Card>
        </Col>

        <Col xs={24} md={12}>
          <Card title="进程 CPU" loading={!info}>
            <Statistic
              title="CPU 占用（全部核心归一）"
              value={cpuPercent ?? '-'}
              precision={cpuPercent == null ? undefined : 1}
              suffix={cpuPercent == null ? undefined : '%'}
            />
            {cpuPercent != null && (
              <Progress
                percent={Math.min(cpuPercent, 100)}
                status={cpuPercent > 80 ? 'exception' : 'normal'}
                style={{ marginTop: 8 }}
              />
            )}
            {info != null && cpuPercent == null && (
              <Typography.Text type="warning">
                CPU 采样失败，请重新采样。
              </Typography.Text>
            )}
          </Card>
        </Col>

        <Col xs={24} md={12}>
          <Card title="内存 / GC" loading={!info}>
            {info && (
              <>
                <Row gutter={16}>
                  <Col span={8}>
                    <Statistic
                      title="工作集"
                      value={formatBytes(info.workingSetBytes)}
                    />
                  </Col>
                  <Col span={8}>
                    <Statistic
                      title="GC 堆"
                      value={formatBytes(info.gcHeapSizeBytes)}
                    />
                  </Col>
                  <Col span={8}>
                    <Statistic
                      title="可用上限"
                      value={formatBytes(info.gcTotalMemoryLimitBytes)}
                    />
                  </Col>
                </Row>
                <Progress
                  percent={Math.min(workingSet, 100)}
                  format={() =>
                    `${formatBytes(info.workingSetBytes)} / ${formatBytes(info.gcTotalMemoryLimitBytes)}`
                  }
                  style={{ marginTop: 16 }}
                />
                <Typography.Text type="secondary">
                  GC 次数：Gen0 {info.gen0Collections} / Gen1{' '}
                  {info.gen1Collections} / Gen2 {info.gen2Collections}
                  （容器内"可用上限"为配额，非整机物理内存）
                </Typography.Text>
              </>
            )}
          </Card>
        </Col>

        <Col xs={24} md={12}>
          <Card title="线程" loading={!info}>
            {info && (
              <Row gutter={16}>
                <Col span={8}>
                  <Statistic title="托管线程数" value={info.threadCount} />
                </Col>
                <Col span={8}>
                  <Statistic
                    title="线程池可用工作线程"
                    value={info.threadPoolAvailableWorkerThreads}
                  />
                </Col>
                <Col span={8}>
                  <Statistic
                    title="线程池最小线程"
                    value={info.threadPoolMinWorkerThreads}
                  />
                </Col>
              </Row>
            )}
          </Card>
        </Col>

        <Col xs={24} md={12}>
          <Card title="磁盘" loading={!info}>
            {info?.disks.map((disk) => {
              const usedPercent =
                disk.totalBytes > 0
                  ? ((disk.totalBytes - disk.freeBytes) / disk.totalBytes) * 100
                  : 0;
              return (
                <div key={disk.name} style={{ marginBottom: 12 }}>
                  <Typography.Text strong>{disk.name}</Typography.Text>
                  <Typography.Text type="secondary">
                    （{disk.driveFormat}）剩余 {formatBytes(disk.freeBytes)} /
                    共 {formatBytes(disk.totalBytes)}
                  </Typography.Text>
                  <Progress
                    percent={Math.round(usedPercent * 10) / 10}
                    status={usedPercent > 90 ? 'exception' : 'normal'}
                  />
                </div>
              );
            })}
          </Card>
        </Col>
      </Row>
    </PageContainer>
  );
};

export default ServerMonitorPage;
