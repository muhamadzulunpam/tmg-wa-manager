import { Component, computed, input } from '@angular/core';
import { LucideAngularModule } from 'lucide-angular';
import { ICONS } from '../core/icons';

/**
 * Satu-satunya tempat ikon dirender. Nama mengikuti konvensi lucide.dev,
 * sehingga ukuran dan ketebalan garis ikon tetap seragam di seluruh aplikasi.
 */
export type IconSize = number | string;

@Component({
  selector: 'app-icon',
  standalone: true,
  imports: [LucideAngularModule],
  template: `
    <lucide-icon
      class="app-icon"
      [img]="node()"
      [size]="size()"
      [strokeWidth]="stroke()"
      aria-hidden="true"
    ></lucide-icon>
  `
})
export class AppIconComponent {
  readonly name = input.required<string>();
  readonly size = input<IconSize>(18);
  readonly stroke = input<IconSize>(1.75);

  /** Ikon tidak dikenal dirender sebagai lingkaran kecil, bukan merusak layout. */
  readonly node = computed(() => ICONS[this.name()] ?? ICONS['circle-slash']);
}
