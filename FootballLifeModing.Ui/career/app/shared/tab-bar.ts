import { Component, input, output } from '@angular/core';

/** A screen's tabs, with the LT / RT hint either side. */
@Component({
  selector: 'fl-tab-bar',
  template: `
    <div class="tab-bar">
      <span class="pad-btn wide">LT</span>
      @for (t of tabs(); track t) {
        <button class="tab" tabindex="-1" [class.active]="$index === selected()" (click)="pick.emit($index)">{{ t }}</button>
      }
      <span class="pad-btn wide">RT</span>
    </div>
  `,
})
export class TabBar {
  readonly tabs = input.required<string[]>();
  readonly selected = input.required<number>();
  readonly pick = output<number>();
}
