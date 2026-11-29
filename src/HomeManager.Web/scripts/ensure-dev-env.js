// Runs before `npm start`. The "development" configuration in angular.json swaps
// environment.ts for environment.development.ts, which is git-ignored and therefore
// missing in a fresh clone. Create it from environment.ts, but never overwrite it.
const fs = require('fs');
const path = require('path');

const envDir = path.join(__dirname, '../src/environments');
const source = path.join(envDir, 'environment.ts');
const target = path.join(envDir, 'environment.development.ts');

if (fs.existsSync(target)) {
  process.exit(0);
}

fs.copyFileSync(source, target);
console.log(
  'Created src/environments/environment.development.ts from environment.ts. ' +
    'Fill in apiUrl, supabase_url and supabase_anonKey there.'
);
