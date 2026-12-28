/**
 * A stand-in for PSA's certificate API (api.psacard.com/publicapi), answered by the TCGCSV stub's server. The number
 * decides the answer, so each test can make up its own:
 *  - 555xxxxx: Charizard ex from the fixture catalog, GEM MT 10;
 *  - 556xxxxx: Bulbasaur, MINT 9, with a status to look into;
 *  - anything else: PSA doesn't know it.
 * Only `psaToken` is accepted.
 */
import type { IncomingMessage, ServerResponse } from 'node:http';

export const psaToken = 'e2e-psa-access-token-1234';

const certs = {
  '555': {
    SpecID: 1, LabelType: 'LighthouseLabel', Year: '2023', Brand: 'POKEMON SCARLET & VIOLET 151', Category: 'TCG Cards',
    CardNumber: '006', Subject: 'CHARIZARD ex', Variety: 'DOUBLE RARE', GradeDescription: 'GEM MT', CardGrade: '10',
    TotalPopulation: 1234, PopulationHigher: 0, ItemStatus: 'Active',
  },
  '556': {
    SpecID: 2, LabelType: 'LighthouseLabel', Year: '2023', Brand: 'POKEMON SCARLET & VIOLET 151', Category: 'TCG Cards',
    CardNumber: '001', Subject: 'BULBASAUR', Variety: '', GradeDescription: 'MINT', CardGrade: '9',
    TotalPopulation: 77, PopulationHigher: 300, ItemStatus: 'Under review',
  },
} as const;

/** Answers a request for PSA's API; false when it isn't one. */
export function answerPsa(req: IncomingMessage, res: ServerResponse, pathname: string): boolean {
  const match = /^\/publicapi\/cert\/(GetByCertNumber|GetImagesByCertNumber)\/(\d+)$/.exec(pathname);
  if (!match) return false;
  const json = (status: number, body: unknown) =>
    res.writeHead(status, { 'Content-Type': 'application/json; charset=utf-8' }).end(JSON.stringify(body));
  if (req.headers.authorization !== `bearer ${psaToken}`) {
    json(401, { Message: 'Authorization has been denied for this request.' });
    return true;
  }
  const cert = certs[match[2].slice(0, 3) as keyof typeof certs];
  if (!cert) json(200, { IsValidRequest: true, ServerMessage: 'No data found' });
  else if (match[1] === 'GetImagesByCertNumber') json(200, []);
  else json(200, { PSACert: { CertNumber: match[2], IsPSADNA: false, IsDualCert: false, ...cert }, DNACert: null });
  return true;
}
