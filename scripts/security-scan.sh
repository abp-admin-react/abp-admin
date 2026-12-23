#!/usr/bin/env bash
set -uo pipefail

SEV="${SEV:-CRITICAL,HIGH}"
LEVEL="${LEVEL:-low}"
IMG="${1:-}"

cd "$(dirname "$0")/.."
fail=0

echo "### 1) .NET 依赖（直接 + 传递）"
dotnet restore backend/AbpAdmin.slnx >/dev/null
out=$(dotnet list backend/AbpAdmin.slnx package --vulnerable --include-transitive 2>&1)
bad=$(printf '%s\n' "$out" | grep -E "(${SEV//,/|})" || true)
if [ -n "$bad" ]; then
  printf '%s\n' "$out" | grep -E '^\s*>' | sort -u
  echo "!! 存在 ${SEV} 级别的 .NET 依赖通告"
  [ -n "${STRICT:-}" ] && fail=1
else
  echo "OK：无 ${SEV} 级 .NET 依赖通告"
fi

echo "### 2) 前端依赖（只卡生产树）"
if [ -f web/pnpm-lock.yaml ]; then
  if (cd web && pnpm audit --prod --audit-level="$LEVEL"); then
    echo "OK：生产树无 ${LEVEL} 级以上通告"
  else
    echo "!! 生产树存在 ${LEVEL} 级以上通告（构建期 dev 树另计）"
    [ -n "${STRICT:-}" ] && fail=1
  fi
else
  echo "跳过：未找到 web/pnpm-lock.yaml"
fi

echo "### 3) 镜像层（需给镜像 tag，或设 IMG=...）"
if [ -z "$IMG" ]; then
  echo "跳过：用法 $0 <image:tag>，例如 abp-lab2-host:latest"
elif ! command -v trivy >/dev/null 2>&1; then
  echo "跳过：未安装 trivy（或不在 PATH）"
else
  export TRIVY_DB_REPOSITORY="${TRIVY_DB_REPOSITORY:-public.ecr.aws/aquasecurity/trivy-db:2}"
  if trivy image --severity "$SEV" --ignore-unfixed --exit-code 1 --quiet "$IMG"; then
    echo "OK：$IMG 无 ${SEV} 级（有修复版本的）通告"
  else
    echo "!! $IMG 命中 ${SEV} 级通告"
    fail=1
  fi
fi

echo "### 提醒：基础镜像按 digest 钉版，刷新请 pull 新 digest 后复扫"
grep -rhoE "FROM [A-Za-z0-9._/:@-]+@sha256:[0-9a-f]{12}" backend web --include=Dockerfile* 2>/dev/null | sort -u | sed 's/^/  pinned: /'

exit $fail
