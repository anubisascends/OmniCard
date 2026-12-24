import { test } from '../fixtures';
import { asksForAToken, markACopyAsGraded, savePsaToken, verifyAndAddASlab, warnsAboutBadCertificates } from '../slabFlows';

test.describe('slabs', () => {
  // One test: the token is a setting the whole server shares, and the look-ups need it.
  test('a PSA token is saved and tested, and a scanned slab is verified and added', async ({ page }) => {
    await savePsaToken(page);
    await verifyAndAddASlab(page);
    await warnsAboutBadCertificates(page);
  });

  test('a copy is marked as graded by hand and made raw again', async ({ page }) => {
    await markACopyAsGraded(page);
  });

  test('without a token, Verify slab says where to add one', async ({ page }) => {
    await asksForAToken(page);
  });
});
