namespace Nafas.Domain.Constants;

public static class AppRoles
{
    public const string Doctor = "Doctor";
    public const string Student = "Student";
    public const string Admin = "Admin";

        public static readonly string[] SelfRegistrable = { Doctor, Student };

    public static readonly string[] All = { Doctor, Student, Admin };
}
