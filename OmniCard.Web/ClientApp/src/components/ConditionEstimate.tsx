import { useState } from 'react';
import type { MouseEvent as ReactMouseEvent } from 'react';
import { useTranslation } from 'react-i18next';
import { Box, Chip, Popover, Stack, Tooltip, Typography } from '@mui/material';
import FiberManualRecordIcon from '@mui/icons-material/FiberManualRecord';
import { useFormatters } from '../i18n/format';
import type { CenteringRatioDto, ConditionEstimateDto } from '../api/types';

/** The confidence dot's colour: never the only signal (the chip's tooltip and the breakdown name it). */
const LEVEL_COLOR = { High: 'success.main', Medium: 'warning.main', Low: 'text.disabled' } as const;

/** "LP (est.)" with a confidence dot. Click opens the breakdown when `interactive`. Renders nothing for an
 * estimate without a condition (nothing could be measured) unless `showUnmeasured`. */
export function EstimateChip({
  estimate,
  size = 'small',
  interactive = true,
  showUnmeasured = false,
}: {
  estimate: ConditionEstimateDto;
  size?: 'small' | 'medium';
  interactive?: boolean;
  showUnmeasured?: boolean;
}) {
  const { t } = useTranslation();
  const [anchor, setAnchor] = useState<HTMLElement | null>(null);
  if (!estimate.condition && !showUnmeasured) return null;
  const label = estimate.condition
    ? t('scan.grading.chip', { condition: t(`common.conditions.${estimate.condition}`) })
    : t('scan.grading.notMeasuredChip');
  const open = (e: ReactMouseEvent<HTMLElement>) => {
    e.stopPropagation();
    setAnchor(e.currentTarget);
  };
  return (
    <>
      <Tooltip title={t('scan.grading.chipTooltip', { level: t(`scan.grading.level.${estimate.confidenceLevel}`) })}>
        <Chip
          size={size}
          variant="outlined"
          icon={
            <FiberManualRecordIcon
              sx={{ '&&': { color: LEVEL_COLOR[estimate.confidenceLevel] ?? LEVEL_COLOR.Low }, fontSize: 12 }}
            />
          }
          label={label}
          onClick={interactive ? open : undefined}
        />
      </Tooltip>
      {interactive && (
        <Popover
          open={!!anchor}
          anchorEl={anchor}
          onClose={() => setAnchor(null)}
          onClick={(e) => e.stopPropagation()}
          anchorOrigin={{ vertical: 'bottom', horizontal: 'left' }}
        >
          <Box sx={{ p: 2, maxWidth: 360 }}>
            <EstimateBreakdown estimate={estimate} />
          </Box>
        </Popover>
      )}
    </>
  );
}

function ratio(t: ReturnType<typeof useTranslation>['t'], fmt: ReturnType<typeof useFormatters>, c: CenteringRatioDto) {
  const pair = (v: number) => `${fmt.number(Math.round(v))}/${fmt.number(100 - Math.round(v))}`;
  return t('scan.grading.centeringValue', { leftRight: pair(c.leftRight), topBottom: pair(c.topBottom) });
}

/** Why the estimate says what it says: the condition and confidence, each axis, centering and the
 * limitations. `chosen` is the copy's actual condition, noted when it differs from the estimate. */
export function EstimateBreakdown({ estimate, chosen }: { estimate: ConditionEstimateDto; chosen?: string | null }) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const wearAxes = estimate.axes.filter((a) => a.axis !== 'Centering');
  return (
    <Stack spacing={1}>
      <Typography variant="subtitle2">
        {estimate.condition
          ? t('scan.grading.summary', {
              condition: t(`common.conditions.${estimate.condition}`),
              level: t(`scan.grading.level.${estimate.confidenceLevel}`),
              confidence: fmt.percent(estimate.confidence, 0),
            })
          : t('scan.grading.notMeasured')}
      </Typography>
      {chosen && estimate.condition && chosen !== estimate.condition && (
        <Typography variant="body2" color="text.secondary">
          {t('scan.grading.chosenDiffers', { condition: t(`common.conditions.${chosen}`) })}
        </Typography>
      )}
      <Box component="dl" sx={{ m: 0, display: 'grid', gridTemplateColumns: 'auto 1fr', columnGap: 2, rowGap: 0.25 }}>
        {wearAxes.map((a) => (
          <Box key={a.axis} sx={{ display: 'contents' }}>
            <Typography component="dt" variant="body2" color="text.secondary">
              {t(`scan.grading.axis.${a.axis}`)}
            </Typography>
            <Typography component="dd" variant="body2" sx={{ m: 0 }}>
              {a.measured && a.condition
                ? t('scan.grading.axisValue', {
                    condition: t(`common.conditions.${a.condition}`),
                    score: fmt.number(Math.round(a.score)),
                  })
                : t('scan.grading.axisNotMeasured')}
            </Typography>
          </Box>
        ))}
        <Typography component="dt" variant="body2" color="text.secondary">
          {t('scan.grading.axis.Centering')}
        </Typography>
        <Typography component="dd" variant="body2" sx={{ m: 0 }}>
          {estimate.frontCentering ? ratio(t, fmt, estimate.frontCentering) : t('scan.grading.axisNotMeasured')}
          {estimate.backCentering && (
            <>
              <br />
              {t('scan.grading.backCentering', { value: ratio(t, fmt, estimate.backCentering) })}
            </>
          )}
        </Typography>
      </Box>
      <Typography variant="caption" color="text.secondary">
        {t('scan.grading.centeringNote')}
      </Typography>
      {estimate.defects.length > 0 && (
        <Typography variant="body2">{t('scan.grading.defects', { count: estimate.defects.length })}</Typography>
      )}
      {estimate.hasBack && (
        <Typography variant="body2" color="text.secondary">
          {t('scan.grading.withBack')}
        </Typography>
      )}
      {estimate.limitations.length > 0 && (
        <Box>
          <Typography variant="body2" color="text.secondary">
            {t('scan.grading.limitationsTitle')}
          </Typography>
          <Box component="ul" sx={{ m: 0, pl: 2.5 }}>
            {estimate.limitations.map((l) => (
              <Typography key={l} component="li" variant="body2" color="text.secondary">
                {t(`scan.grading.limitations.${l}`, { defaultValue: l })}
              </Typography>
            ))}
          </Box>
        </Box>
      )}
      <Typography variant="caption" color="text.secondary">
        {t('scan.grading.disclaimer')}
      </Typography>
    </Stack>
  );
}
