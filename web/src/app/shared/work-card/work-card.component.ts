import { ChangeDetectionStrategy, Component, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import { WorkSummaryDto } from '../../core/public-api/public-api.models';
import { accessLabel, workTypeLabel } from '../../core/public-api/work-presenters';

@Component({
  selector: 'app-work-card',
  imports: [RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './work-card.component.html',
  styleUrl: './work-card.component.css',
})
export class WorkCardComponent {
  readonly work = input.required<WorkSummaryDto>();
  protected readonly typeLabel = workTypeLabel;
  protected readonly accessLabel = accessLabel;
}
