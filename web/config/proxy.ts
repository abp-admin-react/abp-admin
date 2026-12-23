const target = process.env.ABP_TARGET || 'https://localhost:44300';

function rewriteLocation(proxyRes: { headers: Record<string, unknown> }) {
  const location = proxyRes.headers.location;
  if (typeof location !== 'string') {
    return;
  }
  proxyRes.headers.location = location.replace(
    /https?:\/\/localhost:443\d+/gi,
    '',
  );
}

const abpProxy = {
  target,
  changeOrigin: true,
  secure: false,
  onProxyRes: rewriteLocation,
};

const abpWsProxy = {
  ...abpProxy,
  ws: true,
};

const apiProxy = {
  '/api/': abpProxy,
  '/signalr-hubs/': abpWsProxy,
};

export default {
  dev: {
    '/api/': abpProxy,
    '/connect/': abpProxy,
    '/.well-known/': abpProxy,
    '/Account/': abpProxy,
    '/Pages/': abpProxy,
    '/dev-login-helper.js': abpProxy,
    '/Abp/': abpProxy,
    '/libs/': abpProxy,
    '/Themes/': abpProxy,
    '/__bundles/': abpProxy,
    '/global-styles.css': abpProxy,
    '/global-scripts.js': abpProxy,
    '/images/': abpProxy,
    '/favicon.svg': abpProxy,
    '/signalr-hubs/': abpWsProxy,
  },
  test: { ...apiProxy },
  pre: { ...apiProxy },
};
