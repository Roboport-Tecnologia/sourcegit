using System;
using System.ComponentModel;

using Mitsuamia;

namespace SourceGit
{
    /// <summary>
    /// What a view does when a view model's property changes, beyond setting one node's
    /// property (which <see cref="Binding.Bind{TNode, T}(TNode, IProperty{TNode, T}, INotifyPropertyChanged, Func{T}, string)"/>
    /// does): <c>Bind.OneWay(vm, nameof(vm.Title), () =&gt; vm.Title, v =&gt; ...)</c>.
    /// </summary>
    public static class Bind
    {
        /// <summary>Shows the property now and whenever it changes. A change raised on
        /// another thread is shown on the app's.</summary>
        /// <remarks>Pass the node it shows on as <paramref name="owner"/> when the source
        /// outlives it, as a list row's item does: the binding ends with the node.</remarks>
        public static void OneWay<T>(INotifyPropertyChanged source, string property, Func<T> get, Action<T> show, Node owner = null)
        {
            show(get());
            PropertyChangedEventHandler handler = (_, e) =>
            {
                if (!string.IsNullOrEmpty(e.PropertyName) && e.PropertyName != property)
                    return;
                if (Application.IsUiThread)
                    show(get());
                else
                    Application.Post(() => show(get()));
            };
            source.PropertyChanged += handler;
            if (owner is not null)
                owner.Destroyed += () => source.PropertyChanged -= handler;
        }

        /// <summary>A search field's text, both ways: the property follows the field when
        /// the platform searches, not at every keystroke.</summary>
        public static void Search(SearchInput input, INotifyPropertyChanged source, string property, Func<string> get, Action<string> set, Node owner = null)
        {
            OneWay(source, property, get, v => input.Text = v ?? "", owner ?? input);
            input.Searched += set;
        }
    }
}
