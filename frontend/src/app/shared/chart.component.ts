import {
  Component,
  ElementRef,
  Input,
  ViewChild,
  afterNextRender,
  signal
} from '@angular/core';
import { Chart, ChartConfiguration, registerables } from 'chart.js';

Chart.register(...registerables);

/** Gaya dasar Chart.js diset satu kali agar semua grafik memakai tipografi & tooltip yang sama. */
Chart.defaults.font.family = "'DM Sans', system-ui, sans-serif";
Chart.defaults.font.size = 11;
Chart.defaults.color = '#9aa5a1';
Chart.defaults.plugins.legend.labels.usePointStyle = true;
Chart.defaults.plugins.legend.labels.pointStyleWidth = 8;
Chart.defaults.plugins.legend.labels.boxHeight = 8;
Chart.defaults.plugins.legend.labels.padding = 14;
Chart.defaults.plugins.legend.labels.font = { size: 11 };
Chart.defaults.plugins.tooltip.backgroundColor = '#101828';
Chart.defaults.plugins.tooltip.titleFont = { size: 11.5, weight: 600 };
Chart.defaults.plugins.tooltip.bodyFont = { size: 11 };
Chart.defaults.plugins.tooltip.padding = 10;
Chart.defaults.plugins.tooltip.cornerRadius = 8;
Chart.defaults.plugins.tooltip.displayColors = true;
Chart.defaults.plugins.tooltip.boxPadding = 4;
Chart.defaults.elements.bar.borderRadius = 4;
Chart.defaults.elements.line.borderWidth = 2;
Chart.defaults.maintainAspectRatio = false;

const GRID = { color: '#eef2f0', drawTicks: false };
const BORDER = { display: false };
const TICKS = { padding: 6 };

/**
 * Pembungkus Chart.js supaya tiap halaman tidak perlu mengelola canvas sendiri.
 * Config diganti lewat @input dan chart dirender ulang, bukan dibuat berulang.
 *
 * Tipe config dibuat longgar: ChartConfiguration<ChartType> (union) hanya
 * mengizinkan opsi yang sama rata untuk semua tipe chart, sehingga opsi khusus
 * seperti `cutout` (doughnut) atau `indexAxis` (bar) akan ditolak TypeScript.
 */
export type AnyChartConfig = ChartConfiguration<any, any, any>;

@Component({
  selector: 'app-chart',
  standalone: true,
  template: `<div class="app-chart"><canvas #canvas></canvas></div>`
})
export class ChartComponent {
  @ViewChild('canvas', { static: true }) private canvas!: ElementRef<HTMLCanvasElement>;
  private chart: Chart | null = null;
  private readonly config = signal<AnyChartConfig | null>(null);

  constructor() {
    afterNextRender(() => this.render());
  }

  @Input({ required: true }) set chartConfig(value: AnyChartConfig) {
    this.config.set(value);
    this.render();
  }

  private render(): void {
    const cfg = this.config();
    if (!cfg || !this.canvas) return;

    const userOptions: Record<string, any> = cfg.options ?? {};
    const userScales: Record<string, any> = userOptions['scales'] ?? {};
    const userPlugins: Record<string, any> = userOptions['plugins'] ?? {};

    this.chart?.destroy();
    this.chart = new Chart(this.canvas.nativeElement, {
      ...cfg,
      options: {
        ...userOptions,
        responsive: true,
        maintainAspectRatio: false,
        plugins: {
          ...userPlugins,
          legend: { position: 'bottom', ...(userPlugins['legend'] ?? {}) }
        },
        scales: {
          ...userOptions['scales'],
          x: { grid: GRID, border: BORDER, ticks: TICKS, ...(userScales['x'] ?? {}) },
          y: { grid: GRID, border: BORDER, ticks: TICKS, ...(userScales['y'] ?? {}) }
        }
      }
    });
  }
}
