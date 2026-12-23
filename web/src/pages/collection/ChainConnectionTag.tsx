import { Tag } from 'antd';
import { useEffect, useState } from 'react';
import { type ChainConnState, onChainConnState } from '@/abp/chainSignalR';

export default function ChainConnectionTag() {
  const [state, setState] = useState<ChainConnState>('disconnected');
  useEffect(() => onChainConnState(setState), []);

  if (state === 'connected') return <Tag color="success">实时推送：已连接</Tag>;
  if (state === 'connecting') return <Tag color="warning">连接中…</Tag>;
  return <Tag color="error">已断开，重连中</Tag>;
}
