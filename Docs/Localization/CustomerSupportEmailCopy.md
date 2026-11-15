# Customer support email text

The source workbook is `outputs/01a1dd98-d3a2-7a73-95b4-7d8df67ba05e/CustomerSupportEmailTranslations.xlsx`.

Edit translations in its `Email Copy` sheet. Keep the localization keys and locale headers unchanged. To regenerate the runtime resource, run:

```sh
python3 Tools/Localization/export_support_email_copy.py
```

The exporter checks that all required keys have text for the 11 released locales, then writes `Assets/Resources/Localization/SupportEmailCopy.json`. The game reads that generated resource through `CustomerSupportEmailCopy` and resolves the selected locale using `ProjectSLocalization.FallbackCodes`. Do not edit the generated JSON directly.

The Main scene's Settings `Button_Customer Support` opens an email draft to `komopirates@gmail.com`. It inserts the current player UID and leaves the issue field ready for the player to fill in. Its button label uses the existing `settings.help` localization entry.
