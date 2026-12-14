import { useState } from 'react';
import { Link as RouterLink } from 'react-router-dom';
import { useQuery } from '@tanstack/react-query';
import { Alert, Box, Button, CircularProgress, Stack, Typography } from '@mui/material';
import { useEdition } from '../context/useEdition';
import HistoryIcon from '@mui/icons-material/History';
import { useTranslation } from 'react-i18next';
import { api } from '../api/client';
import type { IntakePriceBasis } from '../api/types';
import { useFormatters } from '../i18n/format';
import { usePermissions } from '../context/usePermissions';
import { useSite } from '../context/SiteContext';
import { ScanPage, type IntakeScanCard } from './ScanPage';
import { IntakeQuoteView, type IntakeBought, type IntakeLineChoice } from '../components/intake/IntakeQuoteView';

/**
 * Intake — buying singles over the counter. Step one is the Scan page in intake mode (scan, match,
 * correct); "Complete" opens step two, the quote. The Scan page stays mounted (just hidden) while the
 * quote is open, so going back keeps every scan; once the cards are bought they leave the scan list.
 */
export function IntakePage() {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const { can } = usePermissions();
  const { isPersonal } = useEdition();
  // Cards are bought at the site picked in the top bar (with one site, always that one).
  const { siteId, sites, multiSite } = useSite();
  const intakeSite = siteId ?? (multiSite ? undefined : sites.find((s) => s.isDefault)?.id);
  const intakeSiteName = multiSite ? sites.find((s) => s.id === intakeSite)?.name : undefined;
  const settings = useQuery({
    queryKey: ['intake-settings', intakeSite ?? null],
    queryFn: () => api.intakeSettings(intakeSite),
  });
  const [cards, setCards] = useState<IntakeScanCard[] | null>(null);
  const [choices, setChoices] = useState<Record<string, IntakeLineChoice>>({});
  const [basis, setBasis] = useState<IntakePriceBasis>('Market');
  const [boughtKeys, setBoughtKeys] = useState<string[]>();
  const [bought, setBought] = useState<IntakeBought | null>(null);

  const onBought = (b: IntakeBought) => {
    const keys = (cards ?? []).map((c) => c.key);
    setBoughtKeys(keys);
    setChoices((prev) => Object.fromEntries(Object.entries(prev).filter(([k]) => !keys.includes(k))));
    setCards(null);
    setBought(b);
    window.scrollTo({ top: 0 });
  };

  return (
    <Stack spacing={2}>
      <Stack direction="row" alignItems="center" spacing={1}>
        <Typography variant="h4" sx={{ flexGrow: 1 }}>
          {t('intake.title')}
        </Typography>
        {can('intake.history') && (
          <Button component={RouterLink} to="/intake/history" startIcon={<HistoryIcon />}>
            {t('intake.history')}
          </Button>
        )}
      </Stack>
      {!cards && (
        <Typography variant="body2" color="text.secondary" sx={{ mt: -1 }}>
          {t('intake.intro')}
        </Typography>
      )}
      {multiSite && intakeSite === undefined && can('intake.buy') && (
        <Alert severity="info">{t('intake.pickSite')}</Alert>
      )}
      {intakeSite !== undefined && settings.data && settings.data.locationId == null && can('intake.buy') && (
        <Alert severity="warning">
          {intakeSiteName ? t('intake.noLocationAtSite', { site: intakeSiteName }) : t('intake.noLocation')}
        </Alert>
      )}
      {bought && !cards && (
        <Alert
          severity="success"
          onClose={() => setBought(null)}
          action={
            <Stack direction="row" spacing={1}>
              {/* Trade credit is often spent at once: open the counter with the seller already on the sale. */}
              {!isPersonal && can('sales.counter.sell') && bought.result.customerId != null && (
                <Button
                  color="inherit"
                  size="small"
                  component={RouterLink}
                  to={`/counter?customer=${bought.result.customerId}`}
                >
                  {t('intake.buy.startSale')}
                </Button>
              )}
              {can('intake.history') && (
                <Button color="inherit" size="small" component={RouterLink} to={`/intake/history?id=${bought.result.intakeId}`}>
                  {t('intake.buy.viewHistory')}
                </Button>
              )}
            </Stack>
          }
        >
          {t('intake.buy.done', {
            count: bought.result.cardCount,
            cash: fmt.money(bought.result.cashPaid),
            trade: fmt.money(bought.result.tradePaid),
          })}
          {bought.customerName != null && bought.result.customerCreditBalance != null && bought.result.tradePaid > 0 && (
            <Box component="span" sx={{ display: 'block' }}>
              {t('intake.buy.newBalance', {
                name: bought.customerName,
                amount: fmt.money(bought.result.customerCreditBalance),
              })}
            </Box>
          )}
          {!!bought.result.buyList?.matchedCopies && (
            <Box component="span" sx={{ display: 'block' }}>
              {t('buyList.scan.committed', { count: bought.result.buyList.matchedCopies })}
              {bought.result.buyList.setAsideCopies > 0 &&
                ` ${t('buyList.scan.setAsideDone', {
                  count: bought.result.buyList.setAsideCopies,
                  locations: bought.result.buyList.setAsideLocations.join(', '),
                })}`}
            </Box>
          )}
          {!!bought.result.buyList?.notSetAside && (
            <Box component="span" sx={{ display: 'block' }}>
              {t('buyList.scan.notSetAside', { count: bought.result.buyList.notSetAside })}
            </Box>
          )}
        </Alert>
      )}

      <Box sx={{ display: cards ? 'none' : 'block' }}>
        <ScanPage
          intake={{
            onComplete: (done) => {
              setBought(null);
              setCards(done);
              window.scrollTo({ top: 0 });
            },
            boughtKeys,
            // The site's want list applies (with the global one).
            locationId: intakeSite !== undefined ? settings.data?.locationId : undefined,
          }}
        />
      </Box>

      {cards &&
        (settings.data ? (
          <IntakeQuoteView
            cards={cards}
            choices={choices}
            onChoicesChange={setChoices}
            basis={basis}
            onBasisChange={setBasis}
            settings={settings.data}
            siteId={intakeSite}
            siteName={intakeSiteName}
            onBack={() => setCards(null)}
            onBought={onBought}
          />
        ) : settings.isError ? (
          <Alert severity="error">{(settings.error as Error).message}</Alert>
        ) : (
          <CircularProgress />
        ))}
    </Stack>
  );
}
