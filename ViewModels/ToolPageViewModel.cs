using Prism.Commands;
using Prism.Mvvm;
using RAM100_PRISM_2.Models;
using System;
using System.Collections.ObjectModel;
using System.Linq;

namespace RAM100_PRISM_2.ViewModels
{
    public class ToolPageViewModel : BindableBase
    {
        private ObservableCollection<Ingredient> _ingredients;
        private double _totalWeight;
        private double _totalPercentage;
        private bool _isPercentageValid;
        private string _percentageStatusText;

        public ToolPageViewModel()
        {
            Ingredients = new ObservableCollection<Ingredient>();
            AddIngredientCommand = new DelegateCommand(AddIngredient);
            RemoveIngredientCommand = new DelegateCommand<Ingredient>(RemoveIngredient);
            ClearCommand = new DelegateCommand(ClearAll);

            AddInitialIngredients();

            Ingredients.CollectionChanged += (s, e) => Recalculate();
        }

        public ObservableCollection<Ingredient> Ingredients
        {
            get => _ingredients;
            set => SetProperty(ref _ingredients, value);
        }

        public double TotalWeight
        {
            get => _totalWeight;
            set
            {
                if (SetProperty(ref _totalWeight, value))
                    Recalculate();
            }
        }

        public double TotalPercentage
        {
            get => _totalPercentage;
            set => SetProperty(ref _totalPercentage, value);
        }

        public bool IsPercentageValid
        {
            get => _isPercentageValid;
            set => SetProperty(ref _isPercentageValid, value);
        }

        public string PercentageStatusText
        {
            get => _percentageStatusText;
            set => SetProperty(ref _percentageStatusText, value);
        }

        public DelegateCommand AddIngredientCommand { get; }
        public DelegateCommand<Ingredient> RemoveIngredientCommand { get; }
        public DelegateCommand ClearCommand { get; }

        private void AddInitialIngredients()
        {
            AddIngredientInternal("Al", 20);
            AddIngredientInternal("Na2SO4", 64);
            AddIngredientInternal("DOA", 8);
            AddIngredientInternal("HTPB", 8);
        }

        private void AddIngredientInternal(string name, double percentage)
        {
            var ingredient = new Ingredient { Name = name, Percentage = percentage };
            ingredient.PropertyChanged += (s, e) =>
            {
                if (e.PropertyName == nameof(Ingredient.Percentage))
                    Recalculate();
            };
            Ingredients.Add(ingredient);
        }

        private void AddIngredient()
        {
            AddIngredientInternal("新成分", 0);
        }

        private void RemoveIngredient(Ingredient ingredient)
        {
            if (ingredient != null)
                Ingredients.Remove(ingredient);
        }

        private void Recalculate()
        {
            TotalPercentage = Ingredients.Sum(i => i.Percentage);
            IsPercentageValid = Math.Abs(TotalPercentage - 100) < 0.01;

            if (TotalPercentage < 0.01 && Ingredients.Count > 0)
            {
                PercentageStatusText = "";
            }
            else if (IsPercentageValid)
            {
                PercentageStatusText = "  \u2713";
            }
            else
            {
                double deviation = TotalPercentage - 100;
                PercentageStatusText = deviation > 0
                    ? $"  +{deviation:F2}%"
                    : $"  {deviation:F2}%";
            }

            if (TotalWeight > 0 && IsPercentageValid)
            {
                foreach (var ingredient in Ingredients)
                    ingredient.Weight = TotalWeight * ingredient.Percentage / 100;
            }
            else
            {
                foreach (var ingredient in Ingredients)
                    ingredient.Weight = 0;
            }
        }

        private void ClearAll()
        {
            Ingredients.Clear();
            TotalWeight = 0;
            AddInitialIngredients();
        }
    }
}
