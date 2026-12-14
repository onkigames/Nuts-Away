using System;

namespace NaughtyAttributes
{
    [AttributeUsage(AttributeTargets.Field, AllowMultiple = false, Inherited = true)]
    public class FoldGroupAttribute : MetaAttribute, IGroupAttribute
    {
        public string Name { get; private set; }

        public FoldGroupAttribute(string name)
        {
            Name = name;
        }
    }
}
