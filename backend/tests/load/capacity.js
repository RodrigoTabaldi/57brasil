import http from 'k6/http';
import { check, sleep } from 'k6';
import { Rate } from 'k6/metrics';

// Explicitly identify a disposable staging environment before running a large test.
if (__ENV.TARGET_ENV !== 'staging' || !__ENV.BASE_URL) {
  throw new Error('Set TARGET_ENV=staging and BASE_URL to an isolated staging deployment.');
}
const base = __ENV.BASE_URL.replace(/\/$/, '');
if (/^https?:\/\/(?:www\.)?(?:57brasil\.com\.br|89\.117\.145\.23)(?::\d+)?(?:\/|$)/i.test(base)) {
  throw new Error('The capacity profile must not target the production site or its known IP.');
}
const profile = __ENV.PROFILE || 'capacity';
if (!['smoke', 'capacity'].includes(profile)) throw new Error('PROFILE must be smoke or capacity.');
const badResponse = new Rate('catalog_bad_response');
const recoveryText = 'Não foi possível carregar';

export const options = {
  scenarios: {
    browsing: {
      executor: 'ramping-vus', startVUs: 0,
      stages: profile === 'smoke' ? [{ duration: '5s', target: 3 }, { duration: '15s', target: 3 }, { duration: '5s', target: 0 }] : [
        { duration: '2m', target: 100 }, { duration: '3m', target: 100 },
        { duration: '3m', target: 500 }, { duration: '3m', target: 500 },
        { duration: '3m', target: 1000 }, { duration: '3m', target: 1000 },
        { duration: '3m', target: 2500 }, { duration: '3m', target: 2500 },
        { duration: '3m', target: 5000 }, { duration: '5m', target: 5000 },
        { duration: '2m', target: 0 },
      ],
      gracefulRampDown: '30s',
    },
  },
  thresholds: {
    catalog_bad_response: [{ threshold: 'rate<0.01', abortOnFail: true, delayAbortEval: '30s' }],
    'http_req_duration{kind:page}': ['p(95)<1500'],
    'http_req_duration{kind:catalog}': ['p(95)<750'],
    'http_req_duration{kind:search}': ['p(95)<1000'],
  },
};

export default function () {
  const choice = Math.random();
  const query = encodeURIComponent(__ENV.QUERY || 'filtro');
  const [path, kind] = choice < 0.4 ? ['/produtos', 'page']
    : choice < 0.7 ? ['/api/v1/catalog-items?page=1', 'catalog']
    : [`/api/v1/catalog-items?q=${query}`, 'search'];
  const response = http.get(`${base}${path}`, { tags: { kind }, timeout: '8s' });
  const ok = response.status === 200 && (kind !== 'page' || !String(response.body).includes(recoveryText));
  badResponse.add(!ok);
  check(response, { 'response complete and successful': () => ok });
  sleep(9 + Math.random() * 3);
}
