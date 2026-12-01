using System.ComponentModel.DataAnnotations;

namespace ChatSystem.DTO.DtoRequests
{
    // A date of birth cannot be in the future or before 1900 (null is allowed, use [Required] when needed)
    public class DateOfBirthAttribute : ValidationAttribute
    {
        public DateOfBirthAttribute()
        {
            ErrorMessage = "Date of birth must be between 1900 and today.";
        }

        public override bool IsValid(object? value)
        {
            if (value is null)
            {
                return true;
            }
            if (value is not DateTime date)
            {
                return false;
            }
            return date.Year >= 1900 && date.Date <= DateTime.UtcNow.Date;
        }
    }
}
