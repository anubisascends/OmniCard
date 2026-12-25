import { createServer, type AddressInfo } from 'node:net';

/** The text of a message as OmniCard sends it: headers, a blank line, one base64 part. */
const bodyOf = (message: string) => Buffer.from(message.slice(message.indexOf('\r\n\r\n') + 4), 'base64').toString('utf8');

/** A mail server for one test, in the test's own process: takes every message and delivers none. No TLS, no sign-in. */
export async function startMailServer() {
  const messages: { to: string; text: string }[] = [];
  const server = createServer((socket) => {
    let buffer = '';
    let to = '';
    let inData = false;
    const say = (line: string) => socket.write(`${line}\r\n`);
    socket.on('error', () => undefined);
    socket.on('data', (chunk) => {
      buffer += chunk.toString('utf8');
      for (;;) {
        const end = buffer.indexOf(inData ? '\r\n.\r\n' : '\r\n');
        if (end < 0) return;
        const part = buffer.slice(0, end);
        buffer = buffer.slice(end + (inData ? 5 : 2));
        if (inData) {
          inData = false;
          messages.push({ to, text: bodyOf(part) });
          say('250 OK');
        } else if (/^DATA/i.test(part)) {
          inData = true;
          say('354 Go on');
        } else if (/^QUIT/i.test(part)) {
          say('221 Bye');
          socket.end();
          return;
        } else {
          const rcpt = /^RCPT TO:\s*<([^>]*)>/i.exec(part);
          if (rcpt) to = rcpt[1];
          say('250 OK');
        }
      }
    });
    say('220 test');
  });
  await new Promise<void>((resolve) => server.listen(0, '127.0.0.1', resolve));
  return {
    port: (server.address() as AddressInfo).port,
    messages,
    close: () => new Promise<void>((resolve) => server.close(() => resolve())),
  };
}
