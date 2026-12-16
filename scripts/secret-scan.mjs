#!/usr/bin/env node
// Lightweight secret scan of the working tree (no external service). Fails on anything that looks
// like a real credential: private keys, cloud access keys, bearer/JWT tokens, connection strings
// with non-placeholder passwords, and `.env` files that should never be present.
import { readdirSync, readFileSync, statSync } from 'node:fs';
import { join, relative } from 'node:path';

const root = process.cwd();
const skipDirs = new Set(['node_modules', 'bin', 'obj', 'dist', '.git', 'coverage', 'TestResults', 'playwright-report', 'test-results', '.vite']);
const textExtensions = /\.(cs|ts|tsx|js|mjs|json|yaml|yml|md|css|html|props|csproj|slnx|conf|sh|txt|env|example|xml|runsettings|Dockerfile)$/i;
const allowedPlaceholders = ['change-me-local-dev-only', 'correct-horse-battery', 'password-123', 'wrong-password', 'unique-password-123'];

const patterns = [
  { name: 'private key', regex: /-----BEGIN (RSA |EC |OPENSSH |DSA )?PRIVATE KEY-----/ },
  { name: 'AWS access key', regex: /\bAKIA[0-9A-Z]{16}\b/ },
  { name: 'GitHub token', regex: /\bgh[pousr]_[A-Za-z0-9]{36,}\b/ },
  { name: 'Slack token', regex: /\bxox[baprs]-[A-Za-z0-9-]{10,}\b/ },
  { name: 'JWT', regex: /\beyJ[A-Za-z0-9_-]{10,}\.[A-Za-z0-9_-]{10,}\.[A-Za-z0-9_-]{10,}\b/ },
  { name: 'connection string password', regex: /Password=(?!change-me-local-dev-only)[^;"'\s]{8,}/ },
  { name: 'generic secret assignment', regex: /(?:secret|api[_-]?key|token)\s*[:=]\s*["'][A-Za-z0-9+/=_-]{24,}["']/i },
];

// A local `.env` is expected during development; it is only a finding if `.gitignore` would let it
// into the repository.
const gitignore = (() => {
  try {
    return readFileSync(join(root, '.gitignore'), 'utf8').split(/\r?\n/).map((line) => line.trim());
  } catch {
    return [];
  }
})();
const envIgnored = gitignore.includes('.env') || gitignore.includes('.env*') || gitignore.includes('.env.*');

const findings = [];
function walk(dir) {
  for (const entry of readdirSync(dir)) {
    const path = join(dir, entry);
    const rel = relative(root, path);
    const stats = statSync(path);
    if (stats.isDirectory()) {
      if (!skipDirs.has(entry)) walk(path);
      continue;
    }
    if (entry === '.env' || (entry.startsWith('.env.') && !entry.endsWith('.example'))) {
      if (!envIgnored) findings.push(`${rel}: environment file is not covered by .gitignore`);
      continue;
    }
    if (!textExtensions.test(entry) && entry !== 'Dockerfile') continue;
    if (stats.size > 2 * 1024 * 1024) continue;
    const text = readFileSync(path, 'utf8');
    const lines = text.split(/\r?\n/);
    lines.forEach((line, index) => {
      if (allowedPlaceholders.some((placeholder) => line.includes(placeholder))) return;
      for (const pattern of patterns) {
        if (pattern.regex.test(line)) findings.push(`${rel}:${index + 1}: ${pattern.name}`);
      }
    });
  }
}

walk(root);
if (findings.length > 0) {
  console.error('Secret scan found potential credentials:');
  for (const finding of findings) console.error(`  ${finding}`);
  process.exit(1);
}
console.log('Secret scan: no credentials found in the working tree.');
