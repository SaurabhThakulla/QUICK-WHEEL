# QuickWheel v1.6 validation

Static validation completed in the Linux build environment:

- All XAML files are well-formed XML.
- Every `StaticResource` reference resolves to a declared application resource.
- All XAML event-handler names exist in their corresponding code-behind files.
- C# files pass basic brace/parenthesis/bracket balance checks.
- `sample-config.json` parses correctly and uses schema version 5.
- The project retains the previously successful .NET 8 WPF project structure.

Changes specifically checked:

- Dark templates are applied to text boxes, combo boxes, dropdown items, check boxes, scrollbars, lists, buttons, and the slot editor window.
- All default text uses the white foreground palette.
- The slot editor has a dark custom title bar and fixed bottom action buttons.
- Stale configuration values are normalized so opacity cannot make the wheel invisible.
- Hold activation now uses a WPF dispatcher timer and the overlay reasserts topmost state when opened.
- The wheel diameter is capped to the active monitor so it stays visible under display scaling.

A final Windows compilation and runtime test must still be performed by running `BUILD-AND-RUN.bat` on Windows because WPF cannot be compiled or executed in this Linux environment.

## v1.6 activation-key update

- Added an explicit **Change key** control.
- Captures letters, numbers, function keys, Space, and navigation keys.
- Escape cancels key capture.
- Modifier-only activation keys are rejected.
- Saving applies the new virtual key immediately without restarting the app.
