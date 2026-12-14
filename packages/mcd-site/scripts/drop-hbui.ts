import fs from 'node:fs';
import { indexApk, patchApk } from '../src/drop-oreui/apkzip';

const src = process.argv[2];
const out = process.argv[3];
const mode = process.argv[4] || 'js';

const buf = fs.readFileSync(src);
const blob = new Blob([buf]);
const index = await indexApk(blob);

const drop = (name: string) => {
  if (mode === 'all') return name.includes('gui/dist/hbui/');
  return /gui\/dist\/hbui\/index-.*\.(js|html|css)$/.test(name);
};

const outBlob = patchApk(index, [], { shouldDrop: drop });
fs.writeFileSync(out, Buffer.from(await outBlob.arrayBuffer()));
console.log('dropped ->', out);
