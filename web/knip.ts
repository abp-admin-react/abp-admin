import routes from './config/routes';

type Route = { path?: string; component?: string; routes?: Route[] };

function pages(items: Route[]): string[] {
  return items.flatMap(({ component, routes }) => [
    ...(component ? [`src/pages/${component.slice(2)}{.tsx,/index.tsx}`] : []),
    ...(routes ? pages(routes) : []),
  ]);
}

export default {
  entry: [
    'config/{config.ts,md-raw-loader.cjs}',
    'scripts/*.mjs',
    'public/scripts/*.js',
    'src/{access.ts,app.tsx,global.tsx,global.style.ts,loading.tsx}',
    'src/locales/*.ts',
    'src/abp/customer/{browserAdapter,errors,request}.ts',
    'src/services/abpadmin/index.ts',
    ...pages(routes),
  ],
  project: ['**/*.{js,mjs,cjs,ts,tsx,css}'],
  include: ['files', 'exports', 'types', 'duplicates'],
};
