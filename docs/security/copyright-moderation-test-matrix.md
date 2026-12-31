# Матрица тестов copyright и мораториев

В репозитории не найдено исходной нумерованной таблицы C-01…C-10 и M-01…M-10: `docs/phases.md` и `docs/scheduled-run-10-20.md` только ссылаются на такое исследование и перечисляют требуемые группы сценариев. Поэтому нумерация ниже составлена заново по `copyright-workflow.md`, `moderation-policy.md`, требованиям фазы 7 и контракту F1b; она не приписывается отсутствующему внешнему документу. В таблице указаны реально существующие методы из `tests/Memorial.Tests`. Контрактные дополнительные C-11/C-12 вынесены отдельно.

## Copyright

| ID | Проверяемый инвариант | Тестовые методы |
|---|---|---|
| C-01 | Анонимная подача 202, XSRF, необязательная регистрация, валидация целей/ссылок, публичная идемпотентность | `C01_AnonymousComplaintReturns202OpaqueNumberAndNoPrivateFields`; `C01_PublicComplaintRequiresXsrf`; `C01_FalseGoodFaithAndEmptyTargetsAreRejected`; `C01_ForeignTargetAndUnknownSlugHaveDistinctErrors`; `C01_JavascriptEvidenceIsRejectedButRegistrationIsOptional`; `C01_PublicIdempotencyDoesNotDuplicateCaseOrOutbox` |
| C-02 | Email confirmation, приватный access token и доступ сторон | `C03_OutboxContainsTokensAndViewChecksAuthentication`; `C03_ConfirmEmailIsIdempotentAndRejectsWrongToken` |
| C-03 | Приватные контакты не раскрываются, сообщения маскируются | `C04_ContactsAreEncryptedAndOnlyLegalRolesCanDecrypt`; `C04_AuthorAndOutsiderViewRespectOwnershipAndContactPrivacy`; `C04_OppositePartyMessagesMaskEmailButOwnMessageKeepsIt` |
| C-04 | Снимок публичной версии, SHA-256, ограничение переживает новую редакцию | `C02_TargetCapturesPublishedSnapshotAndPartSlugWithoutGuidInput`; `C02_NewPublishedVersionDoesNotBypassTargetRestriction` |
| C-05 | NeedsInformation/reject не являются нарушением; LegalReviewerOnly | `C05_RequestInformationDoesNotCreateViolationOrReputationDelta`; `C05_BeginReviewAndRejectKeepProcessAndResolutionSeparate`; `C05_ModeratorIsForbiddenOnAllLegalStaffRoutes`; `C12_RejectedAndIncompleteCasesDoNotAffectRepeatAssessment` |
| C-06 | Риск-ограничение, 48 часов, скрытие всех выдач и уведомление без контактов | `C06_TemporaryMoratoriumDefaults48HoursAndHidesEveryPublicProjection`; `C06_TemporaryDisableSurvivesMoratoriumExpiryAndNotifiesAuthorOnce` |
| C-07 | Staff idempotency и `expectedVersion` без дублей | `C07_StaffCommandRequiresIdempotencyKey`; `C07_ReplayReturnsCachedVersionTwoWithoutDuplicateSideEffects`; `C07_SameKeyWithDifferentPayloadReturns409WithoutChanges`; `C07_StaleExpectedVersionReturns409` |
| C-08 | LegalHold с основанием/территорией/review date не истекает и требует явного clear | `C08_LegalHoldRequiresTerritory`; `C08_LegalHoldSurvivesExpiryAndReviewDate`; `C08_RestoreIsBlockedUntilLegalHoldIsExplicitlyCleared`; `C08_SecondCaseKeepsWorkHiddenAfterFirstCaseRestore` |
| C-09 | DMCA counter-notice, окно 10–14 рабочих дней, судебное уведомление | `C09_OwnerCanSubmitCounterNoticeByCookie`; `C09_ClaimantTokenAndNonOwnerCannotSubmitCounterNotice`; `C09_DmcaCounterNoticeRequiresAllDeclarations`; `C09_ForwardUsesTenToFourteenBusinessDaysAndSharesTextOnlyAfterReview`; `C09_ProcessorDoesNotRestoreEarlyAndCompletesAtEarliestDate`; `C09_LegalHoldLeavesScheduledStateUntilClearedThenRepeatCompletes`; `C09_GeneralJurisdictionDoesNotGetDmcaDates`; `C09_ActiveCourtActionBlocksUntilClear`; `BusinessCalendarSkipsWeekends` |
| C-10 | Апелляция другому человеку, немедленное восстановление и очистка репутации | `C10_AppealRequiresDifferentReviewerAndRestoresReputationImmediately`; `C10_AcceptedAppealDoesNotClearIndependentLegalHold`; `C10_RejectedAppealDoesNotChangeRestrictions`; `StaffAppealsListIsFlatArrayAndRejectsUnknownStatus` |

### Дополнительные контрактные сценарии

| ID | Инвариант | Тестовые методы |
|---|---|---|
| C-11 | Приватные evidence, реальный SHA-256/формат, authorized download/share, сохранение жалобы после hard delete | `C11_ValidPngUploadComputesRealShaAndDownloadsIdenticalBytes`; `C11_SvgEvidenceIsRejected`; `C11_ExecutableEvidenceIsRejected`; `C11_TextMasqueradingAsPngIsRejected`; `C11_EvidenceAccessAndStaffShareAreAuthorizedAndIdempotent`; `C11_ActiveRestrictionBlocksAuthorDeleteButHardDeleteAfterRestorePreservesCase` |
| C-12 | Repeat infringement только по подтверждениям, без автобана; abuse ведёт к enhanced review, не к отказу канала | `C12_ThreeConfirmedCasesRecommendHumanReviewWithoutAutoBan`; `C12_RejectedAndIncompleteCasesDoNotAffectRepeatAssessment`; `C12_TwoAbuseFlagsCauseEnhancedReviewButNotRejectionAndNormalizeEmailCase`; `LookupHashNormalizesEmailCaseAndWhitespace` |

## Моратории

| ID | Проверяемый инвариант | Тестовые методы |
|---|---|---|
| M-01 | По умолчанию 48 часов; границы 12/168 часов | `CreateUses48HoursByDefault`; `BoundaryDurationsAreAccepted`; `C06_TemporaryMoratoriumDefaults48HoursAndHidesEveryPublicProjection` |
| M-02 | 11 часов и 8 суток отклоняются | `DurationOutsideRangeReturns400` (theory: 11 и 192) |
| M-03 | «Пока не сниму» не имеет `EndsAt` и не истекает | `IndefiniteIgnoresDurationAndDoesNotExpire` |
| M-04 | Роли: гость 401, автор/редактор 403, модератор не удаляет | `GuestGets401WithoutHtmlRedirect`; `AuthorAndMemorialEditorGet403OnStaffEndpoints`; `ModeratorCannotSoftPreviewOrHardDeleteOwnOrForeignWork`; `ModeratorCannotSoftPreviewOrHardDeletePart` |
| M-05 | Идемпотентное создание и одно уведомление; продление даёт новое | `IdempotencyKeyCreatesOneRowAndOneNotification`; `ExtendAppendsHistoryAndSendsSecondNotification`; `MoratoriumEmailIsDeliveredOnceThroughOutboxProcessor`; `OutboxWriterDeduplicatesInLocalBeforeSave` |
| M-06 | История append-only, lift идемпотентен, повторное ограничение — новая строка | `LiftIsIdempotentAndNewRestrictionUsesNewRow`; `ReasonChangeIsAppendOnly`; `ExtendAppendsHistoryAndSendsSecondNotification` |
| M-07 | Работа и часть сразу скрыты из всех публичных проекций и media | `WorkMoratoriumHidesEveryPublicProjectionAndLibrarySummary`; `PartMoratoriumMakesWorkIncompleteAndSkipsPartUntilLift`; `ManagedFileIsHiddenWithWorkMoratoriumButOwnerKeepsAccess` |
| M-08 | Истечение не снимает другой мораторий или LegalHold | `ExpiringOneOfTwoMoratoriumsDoesNotRestoreWork`; `C06_TemporaryDisableSurvivesMoratoriumExpiryAndNotifiesAuthorOnce`; `C08_LegalHoldSurvivesExpiryAndReviewDate` |
| M-09 | Восстановление только после успешной переиндексации и только прежней опубликованной версии | `ExpiryReindexesAndRestoresCatalogSitemapAndRss`; `FailedReindexKeepsWorkHiddenAndPendingUntilSuccessfulRetry`; `ExpiryRestoresPublishedVersionNotNewDraft` |
| M-10 | Причина доступна автору без internal note; апелляция и delete guard соблюдают владение | `MineContainsReasonButNeverInternalNoteOrCreator`; `AppealOwnershipResolutionAndStaffRulesAreEnforced`; `RejectedAppealDoesNotLiftMoratorium`; `ActiveMoratoriumBlocksAuthorSoftDelete` |

## Дополнительные contract/API проверки F1b

`DeclarationEndpointReturnsCanonicalVersionAndSharingNotice`, `StaffCaseListAcceptsCamelCaseStatusAndRejectsUnknownFilter`, `StaffMessageDoesNotRequireCommandVersionAndQueuesSafeNotification`, `StaffCanReadSnapshotButModeratorCannot` покрывают каноническую декларацию, очередь/фильтры, сообщения без версии и приватный audited snapshot.
