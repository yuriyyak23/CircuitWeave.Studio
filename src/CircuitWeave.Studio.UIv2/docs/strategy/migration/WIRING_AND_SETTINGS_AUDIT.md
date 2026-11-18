# Обвязка и настройки UIv2

| Поверхность | Действующий код | Граница |
|---|---|---|
| Shell и документ | `StudioRoot`, `WorkspaceLayout`, `DocumentWorkspace`, `ArtifactDocumentIdentity` | Закладки, расположение и вкладки принадлежат UI. Открытие требует текущей ревизии, SHA и размера. |
| Publication и Recent | `ProjectOverviewPage`, `ProjectPicker`, `ReadOnlyProjectGateway`, `StudioWorkspaceLoader` | Сохранённый путь служит подсказкой. Повторное открытие проходит загрузчик. |
| Setup | `SettingsSetupPage`, `UiPreferenceStore`, `PassiveSetupInspection` | Изменение черновика или закрытие экрана аннулирует предыдущий выбор пути. |
| Tool Center | `ToolCenterWorkspacePage`, `PassiveToolProfile`, публичный reader ToolProviders | Объявленные профили и ручная проверка SHA. Разрешение запуска выдаёт утверждённый host. |
| F12 и сравнение | `ExactSourceTargets`, `ComparisonScope` | Уникальные принятые идентичности. Межревизионное соответствие требует producer-контракта. |
| Retire | `RetireWorkspacePage`, `RetireObservationProjection` | Порядок sequence действует внутри одного документа. Clock/timebase и 4×8 typed lane остаются у producer. |

Применяйте [контракты данных и доверия](../DATA-AND-TRUST.md) и [критерии приёмки](../ACCEPTANCE.md). Планы настройки и запуска внешних программ принадлежат [External Tools roadmap](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/docs/roadmap/External_Tools_Refactor_Plan.md).
