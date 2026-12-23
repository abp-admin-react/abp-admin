export function uploadForm(
  body: object,
  fileField: 'File' | 'Files' | 'Content' | 'FileContents',
  files?: File | File[],
) {
  const form = new FormData();
  const appendValues = (field: string, values: unknown[]) => {
    values.forEach((value) => {
      form.append(field, (value || '') as string | Blob);
    });
  };

  if (Array.isArray(files)) {
    appendValues(fileField, files);
  } else if (files) {
    form.append(fileField, files);
  }

  for (const [field, value] of Object.entries(body)) {
    if (value == null) continue;
    if (Array.isArray(value)) {
      appendValues(field, value);
    } else if (
      typeof value === 'object' &&
      Object.prototype.toString.call(value) !== '[object File]'
    ) {
      form.append(
        field,
        new Blob([JSON.stringify(value)], { type: 'application/json' }),
      );
    } else {
      form.append(field, value);
    }
  }
  return form;
}
