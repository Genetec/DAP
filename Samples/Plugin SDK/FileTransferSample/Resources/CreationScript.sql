IF OBJECT_ID(N'dbo.UploadedFile', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.UploadedFile
    (
        FileName nvarchar(255) NOT NULL PRIMARY KEY,
        Content varbinary(max) NOT NULL,
        Checksum binary(32) NOT NULL
    );
END;
