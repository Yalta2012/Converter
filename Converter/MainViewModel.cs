using CommunityToolkit.Mvvm.ComponentModel;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Converter
{
    public partial class MainViewModel : ObservableObject
    {
        private bool _isConverting = false;
        [ObservableProperty]

        public partial String ErrorMessage { get; set; }

        [ObservableProperty]
        public partial DateTime CurrentTime { get; set; } = DateTime.Now;

        public string CurrentDateString => CurrentTime.ToString("dd.MM.yyyy");
        partial void OnCurrentTimeChanged(DateTime value)
        {

            if (DayRates.ContainsKey(CurrentTime)){
                Currencies = new ObservableCollection<CurrencyRate>( DayRates[CurrentTime].Values.ToList());
                ErrorMessage = "";
            }
            else
            {
                var newDate = Task.Run(() => GetNearestDate(CurrentTime))
                    .GetAwaiter().GetResult();
                    //GetNearestDate(CurrentTime).Result;

                if (newDate == null)
                {
                    ErrorMessage = "Error";
                    OnPropertyChanged(nameof(ErrorMessage));
                    return;
                }
                else
                {

                    DayRates[CurrentTime] = Task.Run(() => GetCurrencies(newDate))
                    .GetAwaiter().GetResult();
                    //GetCurrencies(newDate).Result; 
                    ErrorMessage = "";
                    Currencies = new ObservableCollection<CurrencyRate>(DayRates[CurrentTime].Values.ToList());
                    if (newDate.Value != CurrentTime) CurrentTime = newDate.Value;
                    OnPropertyChanged(nameof(Currencies));
                }
            }

            
            
            //ErrorMessage = GetStatusCode(CurrentTime).Result;
            OnPropertyChanged(nameof(CurrentDateString));
        }

        [ObservableProperty]
        public partial ObservableCollection<CurrencyRate> Currencies{ get; set; }  = new();

        [ObservableProperty]
        public partial CurrencyRate FromCurrency { get; set; } = new();
        partial void OnFromCurrencyChanged(CurrencyRate value)
        {
            // Пересчитываем при изменении валюты
            if (value != null && ToCurrency != null && !_isConverting)
            {
                _isConverting = true;
                ToAmount = ConvertCurrency(FromCurrency, ToCurrency, FromAmount);
                _isConverting = false;
            }
        }

        [ObservableProperty]
        public partial CurrencyRate ToCurrency { get; set; } = new();
        partial void OnToCurrencyChanged(CurrencyRate value)
        {
            // Пересчитываем при изменении валюты
            if (value != null && FromCurrency != null && !_isConverting)
            {
                _isConverting = true;
                ToAmount = ConvertCurrency(FromCurrency, ToCurrency, FromAmount);
                _isConverting = false;
            }
        }
        [ObservableProperty]
        public partial Decimal FromAmount { get; set; } = new();
        partial void OnFromAmountChanged(Decimal value)
        {
            if (FromCurrency.Value == 0 || ToCurrency.Value == 0) return;

            if (false == _isConverting)
            {
            _isConverting = true;
            ToAmount = ConvertCurrency(FromCurrency, ToCurrency, FromAmount);
            }
            _isConverting = false;
        }

        [ObservableProperty]
        public partial Decimal ToAmount { get; set; } = new();
        partial void OnToAmountChanged(Decimal value)
        {
            if (FromCurrency.Value == 0 || ToCurrency.Value == 0) return;
            if (false == _isConverting)
            {
                _isConverting = true;
                FromAmount = ConvertCurrency(ToCurrency, FromCurrency, ToAmount);

                //FromAmount = ConvertCurrency(FromCurrency, ToCurrency, ToAmount);
            }
            _isConverting = false;
        }


        public Dictionary<DateTime, Dictionary<String, CurrencyRate>> DayRates { get; set; } = new Dictionary<DateTime, Dictionary<string, CurrencyRate>>();





        public MainViewModel(){

        }

        public async static Task<DateTime?>  GetNearestDate(DateTime date)
        {
            using var httpClient = new HttpClient();


            while (true)
            {
                string url = $"https://www.cbr-xml-daily.ru/archive/{date.ToString("yyyy/MM/dd", CultureInfo.InvariantCulture)}/daily_json.js";

                try
                {

                    var headResponse = await httpClient.SendAsync(new HttpRequestMessage(HttpMethod.Head, url));
                    if(headResponse.StatusCode == HttpStatusCode.NotFound)
                    {
                        date = date.AddDays(-1);
                        continue;
                    }
                    if(headResponse.StatusCode == HttpStatusCode.OK)
                    {
                        return date;
                    }
                    else
                    {
                        return null;
                    }
                }
                catch (Exception ex)
                {
                    return null;
                }
            }
        }

        static public async Task<Dictionary<String, CurrencyRate>> GetCurrencies(DateTime? date)
        {
            if(date == null) return new Dictionary<string, CurrencyRate>();
            using var httpClient = new HttpClient();

            string url =  $"https://www.cbr-xml-daily.ru/archive/{date.Value.ToString("yyyy/MM/dd", CultureInfo.InvariantCulture)}/daily_json.js";
            httpClient.Timeout = TimeSpan.FromSeconds(1);

            //try
            //{
            var response = await httpClient.GetAsync(url);
            return ParseValuteFromJson(await response.Content.ReadAsStringAsync());
            //}
            
        }
        public static  Dictionary<String, CurrencyRate> ParseValuteFromJson(String json)
        {
            try
            {
                var jsonNode = JsonNode.Parse(json);
                var valuteNode = jsonNode["Valute"];
                if (valuteNode == null)
                    return new Dictionary<string, CurrencyRate>();

                var result = new Dictionary<string, CurrencyRate>();
                foreach (var currencyPair in valuteNode.AsObject())
                {
                    var currencyCode = currencyPair.Key;
                    var currencyNode = currencyPair.Value;

                    var currencyRate = new CurrencyRate(
                        charchode: currencyNode["CharCode"]?.GetValue<string>() ?? currencyCode,
                        nominal: currencyNode["Nominal"]?.GetValue<int>() ?? 1,
                        name: currencyNode["Name"]?.GetValue<string>() ?? string.Empty,
                        value: currencyNode["Value"]?.GetValue<double>() ?? 0
                    );

                    result[currencyCode] = currencyRate;
                }

                // Добавляем рубль
                result["RUB"] = new CurrencyRate("RUB", 1, "Российский рубль", 1);

                return result;
            }
            catch (JsonException ex)
            {
                throw new Exception("Ошибка парсинга JSON", ex);
            }

        }
        public static Decimal ConvertCurrency(CurrencyRate fromCurrency, CurrencyRate toCurrency, Decimal value)
        {
            //return (fromCurrency.Value * fromCurrency.Nominal * value) / (toCurrency.Value * toCurrency.Nominal);
            return (value * toCurrency.Value * toCurrency.Nominal) / (fromCurrency.Value * fromCurrency.Nominal);
        }
    }

    public class CurrencyRate
    {
        public string CharCode { get; set; } = "";
        public int Nominal { get; set; } = 0;
        public string Name { get; set; } = "";
        public decimal Value { get; set; } = decimal.Zero;

        public CurrencyRate(){}
        public CurrencyRate(string charchode, int nominal, string name, double value)
        {
            CharCode = charchode;
            Nominal = nominal;
            Name = name;
            Value = Convert.ToDecimal(value);
        }
        public override string ToString()
        {
            return CharCode + " " + Name;
        }
    }



}



