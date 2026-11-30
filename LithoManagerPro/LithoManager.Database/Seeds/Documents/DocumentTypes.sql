SET NOCOUNT ON;
SET XACT_ABORT ON;

-- Document types of an employee record. IsRequired marks the documents
-- every active employee must have (active and not expired) for the record
-- to be complete. Codes are stable identifiers; names are shown in the UI.
DECLARE @DocumentTypes TABLE
(
    DocumentTypeCode nvarchar(50) NOT NULL PRIMARY KEY,
    Name nvarchar(100) NOT NULL,
    Description nvarchar(250) NULL,
    DefaultIsVisibleToEmployee bit NOT NULL,
    IsRequired bit NOT NULL,
    IsActive bit NOT NULL
);

INSERT INTO @DocumentTypes
(
    DocumentTypeCode,
    Name,
    Description,
    DefaultIsVisibleToEmployee,
    IsRequired,
    IsActive
)
VALUES
(
    N'IdentificationCopy',
    N'Copia del documento de identidad',
    N'Copia de la cédula, DIMEX o pasaporte del colaborador.',
    1,
    1,
    1
),
(
    N'EmploymentContract',
    N'Contrato laboral',
    N'Contrato de trabajo firmado por el colaborador.',
    1,
    1,
    1
),
(
    N'PersonalDataDocument',
    N'Ficha de datos personales',
    N'Datos personales, de contacto y de emergencia del colaborador.',
    1,
    1,
    1
),
(
    N'CriminalRecordCertificate',
    N'Hoja de delincuencia',
    N'Certificado de antecedentes penales.',
    0,
    0,
    1
),
(
    N'AcademicDegree',
    N'Título académico',
    N'Títulos o certificaciones académicas.',
    1,
    0,
    1
),
(
    N'InsuranceDocument',
    N'Póliza o seguro',
    N'Documentación de pólizas o seguros del colaborador.',
    1,
    0,
    1
),
(
    N'Other',
    N'Otro',
    N'Documento adicional del colaborador.',
    0,
    0,
    1
);

UPDATE TargetDocumentType
SET
    TargetDocumentType.Name = SourceDocumentType.Name,
    TargetDocumentType.Description = SourceDocumentType.Description,
    TargetDocumentType.DefaultIsVisibleToEmployee =
        SourceDocumentType.DefaultIsVisibleToEmployee,
    TargetDocumentType.IsRequired = SourceDocumentType.IsRequired,
    TargetDocumentType.IsActive = SourceDocumentType.IsActive,
    TargetDocumentType.UpdatedAtUtc = SYSUTCDATETIME()
FROM Documents.DocumentTypes AS TargetDocumentType
INNER JOIN @DocumentTypes AS SourceDocumentType
    ON SourceDocumentType.DocumentTypeCode =
        TargetDocumentType.DocumentTypeCode
WHERE
    TargetDocumentType.Name <> SourceDocumentType.Name
    OR ISNULL(TargetDocumentType.Description, N'') <>
        ISNULL(SourceDocumentType.Description, N'')
    OR TargetDocumentType.DefaultIsVisibleToEmployee <>
        SourceDocumentType.DefaultIsVisibleToEmployee
    OR TargetDocumentType.IsRequired <> SourceDocumentType.IsRequired
    OR TargetDocumentType.IsActive <> SourceDocumentType.IsActive;

INSERT INTO Documents.DocumentTypes
(
    DocumentTypeCode,
    Name,
    Description,
    DefaultIsVisibleToEmployee,
    IsRequired,
    IsActive
)
SELECT
    SourceDocumentType.DocumentTypeCode,
    SourceDocumentType.Name,
    SourceDocumentType.Description,
    SourceDocumentType.DefaultIsVisibleToEmployee,
    SourceDocumentType.IsRequired,
    SourceDocumentType.IsActive
FROM @DocumentTypes AS SourceDocumentType
WHERE NOT EXISTS
(
    SELECT 1
    FROM Documents.DocumentTypes AS ExistingDocumentType
    WHERE ExistingDocumentType.DocumentTypeCode =
        SourceDocumentType.DocumentTypeCode
);
