import { useState } from 'react';
import { useSearchParams } from 'react-router-dom';
import { Box, Button, MenuItem, Stack, Tab, Tabs, TextField, Tooltip, Typography } from '@mui/material';
import DownloadIcon from '@mui/icons-material/Download';
import { useTranslation } from 'react-i18next';
import { api } from '../api/client';
import { SelectField } from '../components/SelectField';
import { useSite } from '../context/SiteContext';
import { useGame } from '../context/GameContext';
import { useEdition } from '../context/useEdition';
import { RANGE_PRESETS, presetRange, type RangePreset } from '../components/reports/reportDates';
import { SalesReportTab } from '../components/reports/SalesReportTab';
import { PaymentsReportTab } from '../components/reports/PaymentsReportTab';
import { AgingReportTab } from '../components/reports/AgingReportTab';
import { SealedStockTab } from '../components/reports/SealedStockTab';
import { ShiftsReportTab } from '../components/reports/ShiftsReportTab';
import { WriteOffsReportTab } from '../components/reports/WriteOffsReportTab';
import { DepartmentsReportTab } from '../components/reports/DepartmentsReportTab';

type ReportTab = 'sales' | 'departments' | 'payments' | 'shifts' | 'aging' | 'sealed' | 'writeOffs';
const ALL_TABS: ReportTab[] = ['sales', 'departments', 'payments', 'shifts', 'aging', 'sealed', 'writeOffs'];

/** Reports: sales, payments, stock aging and sealed stock for the site picked in the top bar, and the daily
 * journal CSV for the accountant. */
export function ReportsPage() {
  const { t } = useTranslation();
  const { siteId, multiSite } = useSite();
  const { game } = useGame();
  const { isPersonal } = useEdition();
  // Register shifts are part of the counter, which OmniCard Personal doesn't have.
  const TABS = ALL_TABS.filter((k) => k !== 'shifts' || !isPersonal);
  const [params, setParams] = useSearchParams();
  const requested = params.get('tab') as ReportTab | null;
  const tab: ReportTab = requested && TABS.includes(requested) ? requested : 'sales';
  const [preset, setPreset] = useState<RangePreset>('thisMonth');
  const [range, setRange] = useState(() => presetRange('thisMonth'));
  const datesApply = tab === 'sales' || tab === 'departments' || tab === 'payments' || tab === 'shifts' || tab === 'writeOffs';
  const validRange = !!range.from && !!range.to && range.from <= range.to;

  const pickPreset = (p: RangePreset) => {
    setPreset(p);
    if (p !== 'custom') setRange(presetRange(p));
  };
  const setDay = (which: 'from' | 'to', value: string) => {
    setPreset('custom');
    setRange((r) => ({ ...r, [which]: value }));
  };

  return (
    <Box>
      <Typography variant="h4" gutterBottom>{t('reports.title')}</Typography>
      <Typography variant="body2" color="text.secondary" sx={{ mb: 2 }}>{t('reports.intro')}</Typography>

      <Stack direction="row" spacing={1.5} flexWrap="wrap" useFlexGap alignItems="center" sx={{ mb: 2 }}>
        <SelectField size="small" label={t('reports.range.label')} value={preset} onChange={(e) => pickPreset(e.target.value as RangePreset)} sx={{ minWidth: 170 }}>
          {RANGE_PRESETS.map((p) => (
            <MenuItem key={p} value={p}>{t(`reports.range.${p}`)}</MenuItem>
          ))}
        </SelectField>
        <TextField
          size="small"
          type="date"
          label={t('reports.range.from')}
          value={range.from}
          onChange={(e) => setDay('from', e.target.value)}
          slotProps={{ inputLabel: { shrink: true } }}
          error={!validRange}
        />
        <TextField
          size="small"
          type="date"
          label={t('reports.range.to')}
          value={range.to}
          onChange={(e) => setDay('to', e.target.value)}
          slotProps={{ inputLabel: { shrink: true } }}
          error={!validRange}
        />
        <Box sx={{ flex: 1 }} />
        <Tooltip title={t('reports.journalHint')}>
          <span>
            <Button
              variant="outlined"
              startIcon={<DownloadIcon />}
              component="a"
              href={validRange ? api.reportJournalUrl(range.from, range.to, siteId) : undefined}
              disabled={!validRange}
            >
              {t('reports.journal')}
            </Button>
          </span>
        </Tooltip>
      </Stack>

      <Tabs
        value={tab}
        onChange={(_, v: ReportTab) => setParams((p) => { p.set('tab', v); return p; }, { replace: true })}
        variant="scrollable"
        sx={{ mb: 2, borderBottom: 1, borderColor: 'divider' }}
      >
        {TABS.map((k) => (
          <Tab key={k} value={k} label={t(`reports.tabs.${k}`)} />
        ))}
      </Tabs>

      {datesApply && !validRange ? null : tab === 'sales' ? (
        <SalesReportTab from={range.from} to={range.to} siteId={siteId} multiSite={multiSite} isPersonal={isPersonal} />
      ) : tab === 'departments' ? (
        <DepartmentsReportTab from={range.from} to={range.to} siteId={siteId} isPersonal={isPersonal} />
      ) : tab === 'payments' ? (
        <PaymentsReportTab from={range.from} to={range.to} siteId={siteId} />
      ) : tab === 'shifts' ? (
        <ShiftsReportTab from={range.from} to={range.to} siteId={siteId} multiSite={multiSite} />
      ) : tab === 'writeOffs' ? (
        <WriteOffsReportTab from={range.from} to={range.to} siteId={siteId} multiSite={multiSite} />
      ) : tab === 'aging' ? (
        <AgingReportTab siteId={siteId} game={game} />
      ) : (
        <SealedStockTab siteId={siteId} game={game} multiSite={multiSite} />
      )}
    </Box>
  );
}
