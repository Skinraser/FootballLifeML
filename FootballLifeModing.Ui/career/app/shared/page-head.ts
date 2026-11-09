import { Component, input } from '@angular/core';

/**
 * How every screen opens: a quiet eyebrow, the screen's name very large, and one line saying
 * what the screen is for. Anything the screen wants beside it (a button, a status) goes in the
 * projected slot and is laid out at the right-hand end.
 */
@Component({
  selector: 'fl-page-head',
  template: `
    <div class="page-head" [class]="tone()">
      <div>
        @if (eyebrow()) { <span class="eyebrow">{{ eyebrow() }}</span> }
        <h1>{{ heading() }}</h1>
        @if (text()) { <p>{{ text() }}</p> }
      </div>
      <span class="spacer"></span>
      <div class="right"><ng-content /></div>
    </div>
  `,
})
export class PageHead {
  readonly eyebrow = input('');
  readonly heading = input.required<string>();
  readonly text = input('');
  /** Which colour the rule down the left is: '' (yellow), 'info', 'good' or 'purple'. */
  readonly tone = input('');
}
