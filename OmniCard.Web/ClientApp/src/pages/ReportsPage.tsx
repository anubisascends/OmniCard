import { useState } from 'react';
import { Box, Button, MenuItem, Stack, TextField, Tooltip, Typography } from '@mui/material';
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
import { ShrinkageReportTab } from '../components/reports/ShrinkageReportTab';
import { DepartmentsReportTab } from '../components/reports/DepartmentsReportTab';
import { SalesTaxTab } from '../components/reports/SalesTaxTab';
import { AccountingExportTab } from '../components/reports/AccountingExportTab';
import { CustomReportsTab } from '../components/reports/CustomReportsTab';
import { PickReportsTab } from '../components/reports/PickReportsTab';
import { CustomerPurchasesTab } from '../components/reports/CustomerPurchasesTab';
import { REPORT_LEGACY, REPORT_SECTIONS } from '../components/nav/navConfig';
import { SectionHeading, useSectionRoute } from '../components/nav/useSectionRoute';

/** Reports whose numbers are for the picked date range. */
const DATED = ['sales', 'departments', 'payments', 'shifts', 'write-offs', 'shrinkage', 'sales-tax', 'accounting-export'];
/** Reports with files of their own for the accountant: the daily journal's button would only compete with them. */
const OWN_FILES = ['sales-tax', 'accounting-export'];

/** Reports: sales, payments, stock aging and sealed stock for the site picked in the top bar, the daily
 * journal CSV for the accountant, and custom SQL reports. Each report is a sidebar item (`/reports/<report>`); one route serves them
 * all, so the date range stays put while moving between reports. */
export function ReportsPage() {
  const { t } = useTranslation();
  const { siteId, multiSite } = useSite();
  const { game } = useGame();
  const { isPersonal } = useEdition();
  const { section, redirect } = useSectionRoute('/reports', REPORT_SECTIONS, REPORT_LEGACY);
  const tab = section?.key;
  const [preset, setPreset] = useState<RangePreset>('thisMonth');
  const [range, setRange] = useState(() => presetRange('thisMonth'));
  const datesApply = !!tab && DATED.includes(tab);
  const validRange = !!range.from && !!range.to && range.from <= range.to;

  const pickPreset = (p: RangePreset) => {
    setPreset(p);
    if (p !== 'custom') setRange(presetRange(p));
  };
  const setDay = (which: 'from' | 'to', value: string) => {
    setPreset('custom');
    setRange((r) => ({ ...r, [which]: value }));
  };

  if (redirect) return redirect;
  if (!section) return null;

  // Custom SQL reports bring their own dates (in the query), customer purchases their own optional ones, and pick
  // reports have none: no range, no journal.
  if (tab === 'custom' || tab === 'pick-reports' || tab === 'customer-purchases')
    return (
      <Box>
        <Box sx={{ mb: 1 }}>
          <SectionHeading pageKey="reports.title" section={section} />
        </Box>
        {tab === 'custom' ? (
          <CustomReportsTab />
        ) : tab === 'pick-reports' ? (
          <PickReportsTab siteId={siteId} multiSite={multiSite} />
        ) : (
          <CustomerPurchasesTab siteId={siteId} multiSite={multiSite} />
        )}
      </Box>
    );

  return (
    <Box>
      <Box sx={{ mb: OWN_FILES.includes(section.key) ? 2 : 1 }}>
        <SectionHeading pageKey="reports.title" section={section} />
      </Box>
      {!OWN_FILES.includes(section.key) && (
        <Typography variant="body2" color="text.secondary" sx={{ mb: 2 }}>{t('reports.intro')}</Typography>
      )}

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
        {!OWN_FILES.includes(section.key) && (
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
        )}
      </Stack>

      {datesApply && !validRange ? null : tab === 'sales' ? (
        <SalesReportTab from={range.from} to={range.to} siteId={siteId} multiSite={multiSite} isPersonal={isPersonal} />
      ) : tab === 'departments' ? (
        <DepartmentsReportTab from={range.from} to={range.to} siteId={siteId} isPersonal={isPersonal} />
      ) : tab === 'payments' ? (
        <PaymentsReportTab from={range.from} to={range.to} siteId={siteId} />
      ) : tab === 'shifts' ? (
        <ShiftsReportTab from={range.from} to={range.to} siteId={siteId} multiSite={multiSite} />
      ) : tab === 'write-offs' ? (
        <WriteOffsReportTab from={range.from} to={range.to} siteId={siteId} multiSite={multiSite} />
      ) : tab === 'shrinkage' ? (
        <ShrinkageReportTab from={range.from} to={range.to} siteId={siteId} multiSite={multiSite} />
      ) : tab === 'sales-tax' ? (
        <SalesTaxTab from={range.from} to={range.to} siteId={siteId} multiSite={multiSite} />
      ) : tab === 'accounting-export' ? (
        <AccountingExportTab from={range.from} to={range.to} siteId={siteId} multiSite={multiSite} />
      ) : tab === 'aging' ? (
        <AgingReportTab siteId={siteId} game={game} />
      ) : (
        <SealedStockTab siteId={siteId} game={game} multiSite={multiSite} />
      )}
    </Box>
  );
}
