import { createStyles } from 'antd-style';

export const useStyles = createStyles(({ css, token }) => ({
  editor: css`
    container: role-permissions / inline-size;
    display: flex;
    flex-direction: column;
    gap: 8px;
    min-inline-size: 0;
    min-block-size: 0;
    flex: 1 1 auto;
    overflow: auto;
    block-size: 100%;
    & button { cursor: pointer; }
    & button:disabled { cursor: not-allowed; }
    @media (pointer: coarse) {
      & button { min-block-size: 48px; }
      & label { min-block-size: 48px; min-inline-size: 48px; align-items: center; }
    }
  `,
  filters: css`
    display: grid;
    grid-template-columns: minmax(0, 1fr) auto auto;
    align-items: center;
    gap: 8px;
    flex: none;
    @container role-permissions (width < 38rem) {
      grid-template-columns: minmax(0, 1fr) auto;
      justify-items: start;
      & > :first-child { grid-column: 1 / -1; }
    }
    @container role-permissions (width < 29rem) {
      &[data-unbound=true] {
        display: flex;
        flex-wrap: wrap;
      }
    }
    @container role-permissions (width < 21rem) {
      display: flex;
      flex-wrap: wrap;
    }
  `,
  filterLabel: css`
    @container role-permissions (width < 20rem) {
      &&& {
        font-size: ${token.fontSizeSM}px;
        padding-inline: 4px;
      }
    }
  `,
  toolbar: css`
    display: flex;
    align-items: center;
    color: ${token.colorTextSecondary};
    & button { color: inherit; }
    & button[aria-pressed=true] { color: ${token.colorTextLightSolid}; }
  `,
  detailsLabel: css`
    @container role-permissions (width < 48rem) { display: none; }
  `,
  pane: css`
    min-inline-size: 0;
    min-block-size: 9rem;
    flex: 1 1 auto;
    overflow-y: auto;
    padding-block-end: 6px;
    scrollbar-gutter: stable;
    overscroll-behavior: contain;
    border: 1px solid ${token.colorBorderSecondary};
    border-radius: ${token.borderRadius}px;
    overflow-wrap: anywhere;
    & ul {
      margin: 0;
      padding: 0;
      list-style: none;
    }
    & button:focus-visible, & summary:focus-visible {
      outline: 2px solid ${token.colorPrimary};
      outline-offset: -2px;
    }
    & p { margin: 8px 12px; }
  `,
  treeTools: css`
    display: flex;
    flex-wrap: wrap;
    align-items: center;
    gap: 4px 12px;
    min-block-size: 40px;
    padding: 6px 12px;
    background: ${token.colorFillQuaternary};
    border-block-end: 1px solid ${token.colorBorderSecondary};
    & button { margin-inline-start: auto; }
  `,
  groupCheck: css`
    && {
      min-inline-size: 24px;
      min-block-size: 28px;
      align-items: center;
    }
    &.ant-checkbox-wrapper-disabled > span:last-child:not(.ant-checkbox) {
      color: ${token.colorTextSecondary};
    }
  `,
  tree: css`
    &[aria-label] > li + li { border-block-start: 1px solid ${token.colorBorderSecondary}; }
    &[aria-label] > li > h3 { min-block-size: 42px; }
    &[aria-label] > li > fieldset { padding-block-end: 5px; }
    & & {
      margin-inline-start: 24px;
      @container role-permissions (width < 38rem) {
        margin-inline-start: 11px;
      }
    }
  `,
  node: css`
    &[data-catalog=true] > h3 { font-weight: ${token.fontWeightStrong}; }
    &[data-current=true] > h3, &[data-current=true] > fieldset[tabindex] {
      color: ${token.colorPrimaryText};
      background: ${token.colorPrimaryBg};
    }
  `,
  heading: css`
    display: flex;
    align-items: center;
    padding-inline-start: 12px;
    gap: 0;
    min-block-size: 36px;
    margin: 0;
    color: ${token.colorText};
    font-size: ${token.fontSize}px;
    font-weight: 400;
  `,
  branch: css`
    display: flex;
    align-items: center;
    gap: 7px;
    flex: 1;
    min-inline-size: 0;
    padding: 5px 14px 5px 0;
    border: none;
    text-align: start;
    color: inherit;
    font: inherit;
    background: transparent;
    &:hover { color: ${token.colorPrimaryText}; }
    & > :first-child { flex: none; font-size: 10px; color: ${token.colorTextSecondary}; }
  `,
  contents: css`
    border: none;
    margin: 0;
    padding: 0;
    min-inline-size: 0;
    & > ul[data-verbose], & > div {
      padding-inline: 48px 8px;
      @container role-permissions (width < 38rem) {
        padding-inline-start: 32px;
      }
    }
    &[tabindex] > ul[data-verbose] { padding-inline-start: 29px; }
  `,
  summary: css`
    color: ${token.colorTextSecondary};
    font-size: ${token.fontSizeSM}px;
    font-weight: 400;
    font-variant-numeric: tabular-nums;
  `,
  count: css`
    flex: none;
    margin-inline-start: auto;
    color: ${token.colorTextSecondary};
    font-size: ${token.fontSizeSM}px;
    font-weight: 400;
    font-variant-numeric: tabular-nums;
    &[data-changed=true] { color: ${token.colorPrimaryText}; font-weight: ${token.fontWeightStrong}; }
  `,
  warning: css`
    color: ${token.colorWarningText};
    border: 0;
    background: transparent;
    padding: 0 3px;
  `,
  operations: css`
    display: flex;
    flex-wrap: wrap;
    align-items: start;
    gap: 0 14px;
    &[data-verbose=true] li:not(:last-child) { flex-basis: 100%; }
    &:hover { background: ${token.colorFillQuaternary}; }
    &[hidden] { display: none; }
    & & {
      margin-inline-start: 10px;
      border-inline-start: 1px solid ${token.colorBorderSecondary};
      padding-inline-start: 16px;
    }
  `,
  operation: css`
    min-inline-size: 0;
    max-inline-size: 100%;
    &[data-branch=true] { inline-size: 100%; }

  `,
  item: css`
    display: flex;
    flex-wrap: wrap;
    gap: 1px;
    align-items: center;
    min-block-size: 30px;
    &[data-target=true] {
      background: ${token.colorPrimaryBg};
      border-radius: ${token.borderRadiusSM}px;
      outline: 1px solid ${token.colorPrimaryBorder};
      outline-offset: 2px;
    }
  `,
  checkbox: css`
    overflow-wrap: anywhere;
  `,
  readOnlyLabel: css`
    color: ${token.colorText};
  `,
  toggle: css`
    border: 0;
    padding: 2px;
    background: transparent;
    font-size: 11px;
    color: ${token.colorTextSecondary};
    &:hover { color: ${token.colorPrimaryText}; }
    @media (pointer: coarse) { min-inline-size: 48px; }
  `,
  details: css`
    display: flex;
    align-items: baseline;
    flex-wrap: wrap;
    gap: 2px 10px;
    color: ${token.colorTextSecondary};
    font-size: ${token.fontSizeSM}px;
    & button { font-size: inherit; block-size: auto; padding: 0; white-space: normal; text-align: start; }
  `,
  reference: css`
    color: ${token.colorTextSecondary};
    font-size: ${token.fontSizeSM}px;
    display: flex;
    align-items: center;
    flex-wrap: wrap;
    gap: 4px;
    min-block-size: 28px;
    min-inline-size: 0;
    max-inline-size: 100%;
    & button {
      font-size: inherit;
      block-size: auto;
      max-inline-size: 100%;
      white-space: normal;
      overflow-wrap: anywhere;
      text-align: start;
    }
    & button > span:first-child { min-inline-size: 0; }
  `,
  results: css`
    & > li { padding: 8px 12px; border-block-end: 1px solid ${token.colorBorderSecondary}; }
  `,
}));
