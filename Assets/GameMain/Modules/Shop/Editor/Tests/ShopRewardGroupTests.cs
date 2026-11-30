using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Lokas.Editor.Tests
{
    public sealed class ShopRewardGroupTests
    {
        private readonly List<Object> m_Owned = new();
        private T Own<T>(T obj) where T : Object { m_Owned.Add(obj); return obj; }
        private static void Set(object obj, string field, object value) => obj.GetType()
            .GetField(field, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(obj, value);
        private GameObject Node(string name, Transform parent = null)
        {
            var node = new GameObject(name, typeof(RectTransform));
            if (parent != null) node.transform.SetParent(parent, false); else Own(node);
            return node;
        }
        private RewardItemView Template()
        {
            var root = Node("Template");
            var view = root.AddComponent<RewardItemView>();
            Set(view, "m_content", Node("Amount", root.transform).AddComponent<TextMeshProUGUI>());
            return view;
        }
        private ShopRewardGroupView Group(Transform parent, string name, ShopRewardGroupMatch match, RewardItemView template)
        {
            var node = Node(name, parent);
            var group = node.AddComponent<ShopRewardGroupView>();
            Set(group, "m_Match", match);
            Set(group, "m_Content", (RectTransform)node.transform);
            Set(group, "m_ItemPrefab", template);
            return group;
        }
        private RewardDefinitionSO Definition(string key)
        {
            var definition = Own(ScriptableObject.CreateInstance<RewardDefinitionSO>());
            definition.Configure("common", key, key, null, RewardResourceKind.Currency);
            return definition;
        }
        private static ShopRewardData Quantity(RewardDefinitionSO definition, int count) =>
            new ShopRewardData { target = ShopRewardTarget.Quantity, definition = definition, count = count };

        [TearDown]
        public void TearDown()
        {
            for (int i = m_Owned.Count - 1; i >= 0; i--) if (m_Owned[i] != null) Object.DestroyImmediate(m_Owned[i]);
            m_Owned.Clear();
        }

        [Test]
        public void PromotionLabelsRefreshTheirWholeRootsIndependentlyOnReuse()
        {
            var card = Node("Card");
            var view = card.AddComponent<ShopItemView>();
            ShopLabelBinding Label(string name)
            {
                var root = Node(name, card.transform);
                root.AddComponent<Image>();
                return new ShopLabelBinding { root = root, text = Node("Text", root.transform).AddComponent<TextMeshProUGUI>() };
            }
            var recommendation = Label("Recommendation");
            var discount = Label("Discount");
            var bonus = Label("Bonus");
            Set(view, "m_RecommendationLabel", recommendation);
            Set(view, "m_DiscountLabel", discount);
            Set(view, "m_BonusLabel", bonus);
            var config = Own(ScriptableObject.CreateInstance<ShopItemConfigSO>());
            config.bonusPercent = 12;
            for (int mask = 7; mask >= 0; mask--)
            {
                bool showRecommendation = (mask & 1) != 0;
                bool showDiscount = (mask & 2) != 0;
                bool showBonus = (mask & 4) != 0;
                config.badge = showRecommendation ? ShopBadge.MostPopular : ShopBadge.None;
                config.discountPercent = showDiscount ? 90 : 0;
                config.showBonus = showBonus;
                view.SetData(config, null);
                Assert.That(recommendation.root.activeSelf, Is.EqualTo(showRecommendation));
                Assert.That(discount.root.activeSelf, Is.EqualTo(showDiscount));
                Assert.That(bonus.root.activeSelf, Is.EqualTo(showBonus));
                foreach (var label in new[] { recommendation, discount, bonus })
                {
                    Assert.IsTrue(label.text.gameObject.activeSelf, "The child text is never used as the label's visibility switch");
                    if (!label.root.activeSelf) Assert.That(label.text.text, Is.Empty, "Hidden labels clear stale text");
                }
                if (showDiscount) Assert.That(discount.text.text, Does.Contain("90"));
                if (showBonus) Assert.That(bonus.text.text, Does.Contain("12"));
            }
            config.badge = ShopBadge.BestValue;
            view.RefreshView();
            Assert.IsTrue(recommendation.root.activeSelf);
            Assert.IsFalse(discount.root.activeSelf);
            Assert.IsFalse(bonus.root.activeSelf);
            Assert.That(recommendation.text.text, Is.Not.Empty);
            view.SetData(null, null);
            foreach (var label in new[] { recommendation, discount, bonus })
            {
                Assert.IsFalse(label.root.activeSelf);
                Assert.That(label.text.text, Is.Empty);
            }
        }

        [Test]
        public void SavedPromotionLabelsHaveSeparateBackgroundsAndActiveChildTexts()
        {
            int configured = 0;
            string widgetsDirectory = AssetUtility.GetModuleRoot("Shop") + "/UI/Widgets";
            foreach (string guid in UnityEditor.AssetDatabase.FindAssets("t:Prefab", new[] { widgetsDirectory }))
            {
                string path = UnityEditor.AssetDatabase.GUIDToAssetPath(guid);
                var root = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(path);
                foreach (var view in root.GetComponentsInChildren<ShopItemView>(true))
                {
                    var so = new UnityEditor.SerializedObject(view);
                    var roots = new HashSet<GameObject>();
                    foreach (string field in new[] { "m_RecommendationLabel", "m_DiscountLabel", "m_BonusLabel" })
                    {
                        var binding = so.FindProperty(field);
                        var labelRoot = binding.FindPropertyRelative("root").objectReferenceValue as GameObject;
                        var labelText = binding.FindPropertyRelative("text").objectReferenceValue as TMP_Text;
                        if (labelRoot == null && labelText == null) continue;
                        Assert.IsNotNull(labelRoot, path + ": " + field);
                        Assert.IsNotNull(labelText, path + ": " + field);
                        Assert.IsTrue(roots.Add(labelRoot), "Labels must not share a background root: " + path);
                        Assert.IsTrue(labelText.transform.IsChildOf(labelRoot.transform), path);
                        Assert.IsTrue(labelText.gameObject.activeSelf, path);
                        Assert.IsTrue(labelRoot.GetComponent<Image>().enabled, path);
                        configured++;
                    }
                }
            }
            Assert.That(configured, Is.GreaterThanOrEqualTo(24));
        }

        [Test]
        public void PerRewardIconOverridesRebindAndFallBackWithoutChangingGrantData()
        {
            var texture = Own(new Texture2D(2, 2));
            Sprite Icon() => Own(Sprite.Create(texture, new Rect(0, 0, 2, 2), Vector2.one * .5f));
            var defaultIcon = Icon(); var groupIcon = Icon(); var firstIcon = Icon(); var secondIcon = Icon();
            var definition = Definition("currency.money");
            definition.sprite = defaultIcon;
            var template = Template();
            Set(template, "m_icon", Node("Icon", template.transform).AddComponent<Image>());
            var root = Node("SharedCard");
            var view = root.AddComponent<ShopItemView>();
            var group = Group(root.transform, "Coins", ShopRewardGroupMatch.Remaining, template);
            Set(group, "m_IconOverride", groupIcon);
            Set(view, "m_RewardBox", group.gameObject);
            Set(view, "m_RewardGroups", new List<ShopRewardGroupView> { group });
            var first = Own(ScriptableObject.CreateInstance<ShopItemConfigSO>());
            var second = Own(ScriptableObject.CreateInstance<ShopItemConfigSO>());
            first.rewards.Add(new ShopRewardData { definition = definition, count = 4000, iconOverride = firstIcon });
            second.rewards.Add(new ShopRewardData { definition = definition, count = 500, iconOverride = secondIcon });
            view.SetData(first, null);
            var image = group.GetComponentInChildren<Image>();
            Assert.That(image.sprite, Is.SameAs(firstIcon));
            view.SetData(second, null);
            Assert.That(group.GetComponentInChildren<Image>(), Is.SameAs(image), "Rebinding reuses the reward slot");
            Assert.That(image.sprite, Is.SameAs(secondIcon));
            Assert.That(group.GetComponentInChildren<TMP_Text>().text, Is.EqualTo("x500"));
            second.rewards[0].iconOverride = null;
            view.RefreshView();
            Assert.That(image.sprite, Is.SameAs(groupIcon));
            Set(group, "m_IconOverride", null);
            view.RefreshView();
            Assert.That(image.sprite, Is.SameAs(defaultIcon));
            Assert.That(definition.sprite, Is.SameAs(defaultIcon));
            var grant = second.rewards[0].ToEntry();
            Assert.That(grant.Definition, Is.SameAs(definition));
            Assert.That(grant.Amount, Is.EqualTo(500));
            Assert.That(grant.ResourceKey, Is.EqualTo("currency.money"));
            var noAds = new ShopRewardData { target = ShopRewardTarget.NoAds, iconOverride = firstIcon };
            group.Bind(new[] { noAds });
            Assert.That(image.sprite, Is.SameAs(firstIcon));
            noAds.iconOverride = null;
            group.Bind(new[] { noAds });
            Assert.IsNull(image.sprite);
            Assert.IsFalse(image.enabled, "Missing icons clear the reused slot");
        }

        [Test]
        public void SingleQuantityUnitIconUsesTheRewardOverrideAndDefault()
        {
            var texture = Own(new Texture2D(2, 2));
            var defaultIcon = Own(Sprite.Create(texture, new Rect(0, 0, 2, 2), Vector2.one * .5f));
            var customIcon = Own(Sprite.Create(texture, new Rect(0, 0, 2, 2), Vector2.one * .5f));
            var definition = Definition("currency.money");
            definition.sprite = defaultIcon;
            var root = Node("SingleQuantityCard");
            var view = root.AddComponent<ShopItemView>();
            var icon = Node("UnitIcon", root.transform).AddComponent<Image>();
            Set(view, "m_UnitIcon", icon);
            Set(view, "m_SingleQuantity", true);
            var config = Own(ScriptableObject.CreateInstance<ShopItemConfigSO>());
            config.rewards.Add(new ShopRewardData { definition = definition, count = 50, iconOverride = customIcon });
            view.SetData(config, null);
            Assert.That(icon.sprite, Is.SameAs(customIcon));
            config.rewards[0].iconOverride = null;
            view.RefreshView();
            Assert.That(icon.sprite, Is.SameAs(defaultIcon));
            definition.sprite = null;
            view.RefreshView();
            Assert.IsNull(icon.sprite);
            Assert.IsFalse(icon.enabled);
        }

        [Test]
        public void GroupsMatchResourceIdentityAndReuseItemsAfterRewardsShrink()
        {
            var template = Template();
            var root = Node("Card");
            var view = root.AddComponent<ShopItemView>();
            var box = Node("Rewards", root.transform);
            var coins = Group(box.transform, "Coins", ShopRewardGroupMatch.Definitions, template);
            var rest = Group(box.transform, "Tools", ShopRewardGroupMatch.Remaining, template);
            Set(coins, "m_Definitions", new List<RewardDefinitionSO> { Definition("currency.money") });
            Set(coins, "m_TextFormat", ShopRewardTextFormat.Number);
            Set(view, "m_RewardBox", box);
            Set(view, "m_RewardGroups", new List<ShopRewardGroupView> { coins, rest });
            var item = Own(ScriptableObject.CreateInstance<ShopItemConfigSO>());
            item.viewType = ShopItemViewType.BeginnerPack;
            item.rewards = new List<ShopRewardData> { Quantity(Definition("currency.money"), 4500), Quantity(Definition("hammer"), 3), Quantity(Definition("move"), 2) };
            view.SetData(item, null);
            Assert.That(coins.GetComponentInChildren<TMP_Text>().text, Is.EqualTo("4500"));
            Assert.That(rest.GetComponentsInChildren<RewardItemView>().Length, Is.EqualTo(2));
            var reused = rest.transform.GetChild(0);
            item.rewards.RemoveAt(2);
            view.RefreshView();
            Assert.That(rest.transform.GetChild(0), Is.EqualTo(reused));
            Assert.That(rest.GetComponentsInChildren<RewardItemView>().Length, Is.EqualTo(1));
            item.rewards.Clear();
            view.RefreshView();
            Assert.IsFalse(box.activeSelf);
            item.rewards.Add(Quantity(Definition("hammer"), 9));
            view.RefreshView();
            Assert.IsTrue(box.activeSelf);
            Assert.IsFalse(coins.gameObject.activeSelf);
            Assert.That(rest.GetComponentInChildren<TMP_Text>().text, Is.EqualTo("x9"));
        }

        [Test]
        public void OverlappingGroupsWarnAndNeverDuplicateAReward()
        {
            var root = Node("Card");
            var view = root.AddComponent<ShopItemView>();
            var box = Node("Rewards", root.transform);
            var first = Group(box.transform, "First", ShopRewardGroupMatch.Target, Template());
            var second = Group(box.transform, "Second", ShopRewardGroupMatch.Target, Template());
            Set(first, "m_TextFormat", ShopRewardTextFormat.Hidden);
            Set(view, "m_RewardBox", box);
            Set(view, "m_RewardGroups", new List<ShopRewardGroupView> { first, second });
            var item = Own(ScriptableObject.CreateInstance<ShopItemConfigSO>());
            item.viewType = ShopItemViewType.NoAds;
            item.rewards.Add(new ShopRewardData { target = ShopRewardTarget.NoAds });
            LogAssert.Expect(LogType.Warning, "[Shop] Card: 奖励 1 重复匹配 Second");
            view.SetData(item, null);
            Assert.That(box.GetComponentsInChildren<RewardItemView>().Length, Is.EqualTo(1));
            Assert.That(first.GetComponentInChildren<TMP_Text>().text, Is.Empty);
            view.RefreshView(); // Same configuration warning is not repeated on every refresh.
            LogAssert.NoUnexpectedReceived();
        }

        [Test]
        public void BindingConfiguredProductPreservesPrefabSpritesAndTextColors()
        {
            var root = Node("Card");
            var background = root.AddComponent<Image>();
            var texture = Own(new Texture2D(2, 2));
            var sprite = Own(Sprite.Create(texture, new Rect(0, 0, 2, 2), Vector2.one * .5f));
            background.sprite = sprite;
            var buttonNode = Node("btn_Buy", root.transform);
            var buttonImage = buttonNode.AddComponent<Image>();
            buttonImage.sprite = sprite;
            var button = buttonNode.AddComponent<Button>();
            var title = Node("tmp_Content", root.transform).AddComponent<TextMeshProUGUI>();
            var price = Node("tmp_price", button.transform).AddComponent<TextMeshProUGUI>();
            var bonus = Node("Bonus", root.transform).AddComponent<TextMeshProUGUI>();
            title.color = Color.cyan;
            price.color = Color.green;
            bonus.color = Color.yellow;
            var view = root.AddComponent<ShopItemView>();
            Set(view, "m_BonusLabel", new ShopLabelBinding { root = bonus.gameObject, text = bonus });
            var item = Own(ScriptableObject.CreateInstance<ShopItemConfigSO>());
            item.viewType = ShopItemViewType.NoAds;
            item.hideWhenOwned = true;
            item.productConfig = Own(ScriptableObject.CreateInstance<ShopProductConfigSO>());
            item.productConfig.productId = "test.no_ads";
            item.contentText = "No Ads";
            item.productConfig.fallbackPriceText = "$7.99";

            view.SetData(item, null);
            view.RefreshView();

            Assert.That(background.sprite, Is.SameAs(sprite));
            Assert.That(buttonImage.sprite, Is.SameAs(sprite));
            Assert.That(title.color, Is.EqualTo(Color.cyan));
            Assert.That(price.color, Is.EqualTo(Color.green));
            Assert.That(bonus.color, Is.EqualTo(Color.yellow));
            Assert.That(title.text, Is.EqualTo("No Ads"));
            Assert.That(price.text, Is.EqualTo("$7.99"));
            Assert.IsTrue(item.hideWhenOwned);
        }

        [Test]
        public void ClaimRedDotTreeAggregatesAndClearsWithoutReenteringChildren()
        {
            var tree = new RedDotTree();
            var free = tree.GetOrCreate("Shop/Claims/30001");
            var ad = tree.GetOrCreate("Shop/Claims/30002");
            int notifications = 0;
            tree.Changed += change => { if (change.Path == "Shop.Claims") notifications++; };
            tree.SetCount(free.Path, 1); tree.Refresh();
            tree.SetCount(ad.Path, 1); tree.Refresh();
            Assert.That(tree.GetCount("Shop"), Is.EqualTo(2));
            Assert.That(tree.GetCount("Shop"), Is.EqualTo(2));
            tree.Clear(free.Path); tree.Refresh();
            Assert.That(tree.GetCount("Shop/Claims"), Is.EqualTo(1));
            Assert.That(free.TotalCount, Is.Zero);
            tree.ClearAll(); tree.Refresh();
            Assert.That(tree.GetCount("Shop"), Is.Zero);
            Assert.That(notifications, Is.EqualTo(4));
        }

        [Test]
        public void ItemViewUsesIndependentTitleAndRewardAndBlocksPendingClicks()
        {
            var root = Node("Claim");
            var card = root.AddComponent<ShopItemView>();
            var button = Node("Button", root.transform).AddComponent<Button>();
            var available = Node("Available", button.transform);
            var exhausted = Node("Countdown", button.transform);
            var text = exhausted.AddComponent<TextMeshProUGUI>();
            var title = Node("Title", root.transform).AddComponent<TextMeshProUGUI>();
            var group = Group(root.transform, "Rewards", ShopRewardGroupMatch.Remaining, Template());
            var definition = Definition("currency.money");
            var texture = Own(new Texture2D(2, 2));
            definition.sprite = Own(Sprite.Create(texture, new Rect(0, 0, 2, 2), Vector2.one * .5f));
            var template = (RewardItemView)typeof(ShopRewardGroupView).GetField("m_ItemPrefab", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(group);
            Set(template, "m_icon", Node("Icon", template.transform).AddComponent<Image>());
            Set(card, "m_BtnBuy", button);
            Set(card, "m_TmpContent", title);
            Set(card, "m_RewardBox", group.gameObject);
            Set(card, "m_RewardGroups", new List<ShopRewardGroupView> { group });
            Set(card, "m_AvailableRoot", available);
            Set(card, "m_CountdownRoot", exhausted);
            Set(card, "m_CountdownText", text);
            var item = Own(ScriptableObject.CreateInstance<ShopItemConfigSO>());
            item.contentText = "Daily Coins";
            item.rewards.Add(Quantity(definition, 50));
            int oldCalls = 0, newCalls = 0;
            card.SetData(item, _ => oldCalls++);
            item.contentText = "Free Reward";
            item.rewards[0].count = 300;
            card.SetData(item, _ => newCalls++);
            Assert.That(title.text, Is.EqualTo("Free Reward"));
            Assert.That(group.GetComponentInChildren<TMP_Text>().text, Is.EqualTo("x300"));
            Assert.That(group.GetComponentInChildren<Image>().sprite, Is.SameAs(definition.sprite));
            var apply = typeof(ShopItemView).GetMethod("ApplyPurchaseState", BindingFlags.Instance | BindingFlags.NonPublic);
            apply.Invoke(card, new object[] { ShopBuyResult.Pending, new ShopClaimState(true, 0, null) });
            Assert.IsFalse(button.interactable);
            button.onClick.Invoke();
            Assert.That(newCalls, Is.Zero);
            apply.Invoke(card, new object[] { ShopBuyResult.Success, new ShopClaimState(true, 0, null) });
            button.onClick.Invoke();
            Assert.That(oldCalls, Is.Zero);
            Assert.That(newCalls, Is.EqualTo(1));
            apply.Invoke(card, new object[] { ShopBuyResult.ClaimUnavailable, new ShopClaimState(false, 20940, null) });
            Assert.IsFalse(available.activeSelf);
            Assert.IsTrue(exhausted.activeSelf);
            Assert.That(text.text, Is.EqualTo("05h 49m"));
        }
    }
}
