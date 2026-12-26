// Runs on EdgeOne Pages. Only inspect the prebuilt static assets, no Unity or npm dependencies.
'use strict';
const fs = require('fs');
const path = require('path');
const { gunzipSync } = require('zlib');
const assert = require('assert').strict;
const root = path.resolve(__dirname, '../Web');
const limit = 25000000;
const expected = [
  'index.html', 'studio.js', 'pose3.jpg', 'pose5.jpg', 'pose7.jpg',
  'Build/Web.loader.js', 'Build/Web.framework.js.unityweb',
  'Build/Web.data.unityweb', 'Build/Web.wasm.unityweb'
];
const index = fs.readFileSync(path.join(root, 'index.html'), 'utf8');
assert(!index.includes('{{{'), 'Unity Web template was not expanded');
const assets = [];
function scan(dir) {
  for (const item of fs.readdirSync(dir, { withFileTypes: true })) {
    if (item.name === '.DS_Store') continue;
    const file = path.join(dir, item.name);
    assert(!item.isSymbolicLink(), 'Unexpected symlink in Web');
    if (item.isDirectory()) scan(file);
    else assets.push(path.relative(root, file).split(path.sep).join('/'));
  }
}
scan(root);
assert.deepEqual(assets.sort(), expected.sort(), 'Unexpected Web contents. Rebuild with WebTools.py build.');
for (const name of assets) {
  const file = path.join(root, name);
  const bytes = fs.statSync(file).size;
  assert(bytes > 8 && bytes <= limit, name + ' is empty or exceeds the Pages size limit');
  if (name !== 'index.html') assert(index.includes('"' + name + '"'), 'Missing reference to ' + name);
  if (name.endsWith('.unityweb')) {
    const raw = gunzipSync(fs.readFileSync(file));
    if (name.endsWith('.wasm.unityweb')) {
      assert(WebAssembly.validate(raw), 'Invalid WebAssembly module');
    } else if (name.endsWith('.data.unityweb')) {
      assert(raw.subarray(0, 15).toString() === 'UnityWebData1.0', 'Invalid Unity data');
    } else {
      assert(raw.length > 0, 'Missing Unity framework');
    }
  }
  console.log(name, bytes, 'bytes');
}
console.log('Unity Web files ready for EdgeOne Pages.');
