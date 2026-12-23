import { Navigate, type useAccess, useLocation } from '@umijs/max';
import NetworkConfigPage from './network';
import { Web3RuleSection } from './rules';
import ChainRuntimeSettings from './runtime-settings';
import ScanProvidersPage from './scan-providers';
import CollectionWalletsPage from './wallets';

export function getWeb3ConfigurationSections(
  access: ReturnType<typeof useAccess>,
) {
  const canConfigureRules = access.canConfigureCollectionNetwork;
  return [
    {
      key: 'chain-rules',
      label: '扫链与归集规则',
      help: '设置链上交易的扫描和资金归集规则。',
      available: canConfigureRules,
      render: () => <Web3RuleSection section="Chain" />,
    },
    {
      key: 'network',
      label: '链网络',
      help: '管理可用的链网络及其连接参数。',
      available: access.canAdminNetwork && canConfigureRules,
      render: () => <NetworkConfigPage />,
    },
    {
      key: 'providers',
      label: '第三方扫链',
      help: '设置用于查询链上交易的第三方服务。',
      available: access.canAdminNetwork && canConfigureRules,
      render: () => <ScanProvidersPage />,
    },
    {
      key: 'wallets',
      label: '链上钱包',
      help: '维护各网络的钱包地址和用途，操作前请核对所属网络。',
      available: access.canManageCollectionWallets,
      render: () => <CollectionWalletsPage />,
    },
    {
      key: 'runtime',
      label: '运行设置',
      help: '调整链上服务的运行参数，保存前请核对对现有任务的影响。',
      available: access.canAdminNetwork && canConfigureRules,
      render: () => <ChainRuntimeSettings />,
    },
  ].filter((section) => section.available);
}

export default function Web3ConfigPage() {
  const { search, hash } = useLocation();
  const query = new URLSearchParams(search);
  const setting = query.get('settings') ?? query.get('view') ?? 'network';
  query.delete('view');
  query.set('settings', setting);
  return <Navigate to={`/web3/operations?${query}${hash}`} replace />;
}
