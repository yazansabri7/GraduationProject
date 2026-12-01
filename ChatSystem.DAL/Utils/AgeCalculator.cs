namespace ChatSystem.DAL.Utils
{
    // The only place that computes an age: full years from the date of birth (UTC today)
    public static class AgeCalculator
    {
        public static int Calculate(DateTime dateOfBirth, DateTime today)
        {
            var age = today.Year - dateOfBirth.Year;
            if (dateOfBirth.Date > today.Date.AddYears(-age))
            {
                age--;
            }
            return Math.Max(age, 0);
        }

        // The stored age is only used when there is no date of birth
        public static int FromDateOfBirth(DateTime? dateOfBirth, int storedAge)
        {
            return dateOfBirth.HasValue
                ? Calculate(dateOfBirth.Value, DateTime.UtcNow)
                : storedAge;
        }
    }
}
