using System;

namespace PathClone
{
    public class CustomsDeclarationMatch
    {
        public int Id { get; set; }
        public string Pedimento { get; set; } = string.Empty;
        public string Patente { get; set; } = string.Empty;
        public string Aduana { get; set; } = string.Empty;
        public bool Active { get; set; }
        public DateTime? PaymentDate { get; set; }
    }
}
