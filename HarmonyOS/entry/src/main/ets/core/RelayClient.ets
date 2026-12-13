import { http } from '@kit.NetworkKit';
import {
  decryptEnvelope,
  parseJoinConfirmation,
  ParsedLink,
  QuotaSnapshot
} from './Protocol';

const RELAY_HOST = 'https://ntfy.sh/';

interface GetHeaders {
  'Cache-Control': string;
  Pragma: string;
}

interface PostHeaders {
  'Content-Type': string;
  Firebase: string;
  'Cache-Control': string;
}

function sleep(ms: number): Promise<void> {
  return new Promise<void>((resolve) => {
    setTimeout(() => {
      resolve();
    }, ms);
  });
}

async function performGet(url: string): Promise<string> {
  const req = http.createHttp();
  const headers: GetHeaders = {
    'Cache-Control': 'no-cache, no-store',
    Pragma: 'no-cache'
  };
  try {
    let res: http.HttpResponse;
    try {
      res = await req.request(url, {
        method: http.RequestMethod.GET,
        expectDataType: http.HttpDataType.STRING,
        usingCache: false,
        maxLimit: 8192,
        connectTimeout: 6000,
        readTimeout: 7000,
        header: headers
      });
    } catch (err) {
      throw err instanceof Error ? err : new Error('network');
    }
    if (res.responseCode === 429) {
      throw new Error('limited');
    }
    if (res.responseCode >= 500) {
      throw new Error('network');
    }
    if (res.responseCode !== 200) {
      throw new Error('missing');
    }
    const text = typeof res.result === 'string' ? res.result : JSON.stringify(res.result);
    if (text.trim().length === 0) {
      throw new Error('missing');
    }
    return text;
  } finally {
    req.destroy();
  }
}

async function performPost(url: string, body: string): Promise<string> {
  const req = http.createHttp();
  const headers: PostHeaders = {
    'Content-Type': 'text/plain',
    Firebase: 'no',
    'Cache-Control': 'no-cache'
  };
  try {
    let res: http.HttpResponse;
    try {
      res = await req.request(url, {
        method: http.RequestMethod.POST,
        extraData: body,
        expectDataType: http.HttpDataType.STRING,
        usingCache: false,
        maxLimit: 8192,
        connectTimeout: 6000,
        readTimeout: 7000,
        header: headers
      });
    } catch (err) {
      throw err instanceof Error ? err : new Error('network');
    }
    if (res.responseCode === 429) {
      throw new Error('limited');
    }
    if (res.responseCode !== 200) {
      throw new Error('network');
    }
    const text = typeof res.result === 'string' ? res.result : JSON.stringify(res.result);
    return text;
  } finally {
    req.destroy();
  }
}

export async function fetchFromRelay(link: ParsedLink, previousSent: number): Promise<QuotaSnapshot> {
  if (link.challenge !== null) {
    const joinBody = 'join1.' + link.challenge;
    const replyText = await performPost(RELAY_HOST + link.joinTopic(), joinBody);
    if (!parseJoinConfirmation(replyText, link, link.challenge)) {
      throw new Error('pairing_failed');
    }
  }

  const attempts = link.challenge !== null ? 7 : 1;
  const pollUrl = RELAY_HOST + link.topic() + '/json?poll=1&since=latest';

  for (let i = 0; i < attempts; i++) {
    if (link.challenge !== null) {
      await sleep(2000);
    }
    try {
      const raw = await performGet(pollUrl);
      const nowSec = Math.floor(Date.now() / 1000);
      return decryptEnvelope(raw, link, previousSent, nowSec);
    } catch (err) {
      if (err instanceof Error && err.message === 'limited') {
        throw err;
      }
      if (i === attempts - 1) {
        if (err instanceof Error) {
          throw err;
        }
        throw new Error('network');
      }
    }
  }
  throw new Error('missing');
}

export function describeRelayError(err: Object, pairingMode: boolean): string {
  if (err instanceof Error) {
    if (err.message === 'limited') {
      return '中转服务暂时限流，请稍后再试。';
    }
    if (pairingMode) {
      return '配对未完成，请检查网络并在电脑重新显示配对码。';
    }
    if (err.message === 'missing') {
      return '中转暂无最新数据，请确认电脑端开启并已同步。';
    }
  }
  return pairingMode
    ? '配对未完成，请检查网络并在电脑重新显示配对码。'
    : '无法验证新读数，请检查电脑端和网络。';
}
