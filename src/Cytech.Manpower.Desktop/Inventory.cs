using System.Globalization;
using System.Net.Http;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using Cytech.Manpower.Core;

namespace Cytech.Manpower.Desktop;

public sealed partial class MainWindow
{
    private readonly Dictionary<string, Guid> pendingStock = new();
    private async Task StockCommand(string route, object fields, Func<Guid, object> payload)
    {
        // Ambiguous network retries made with identical input reuse the same request ID for this session.
        var key = route + "|" + JsonSerializer.Serialize(fields);
        if (!pendingStock.TryGetValue(key, out var requestId)) pendingStock[key] = requestId = Guid.NewGuid();
        try { await api.PostAsync(route, payload(requestId)); pendingStock.Remove(key); }
        catch (ApiException ex) when ((int)ex.Status < 500) { pendingStock.Remove(key); throw; }
        await Reload();
    }
    private static string Price(JsonElement x) => x.P("unitPrice").Exists() ? Json.Money(x.D("unitPrice")) : "Not set";
    private TableView ItemsTable(IEnumerable<JsonElement> items, double height = 330) => Table(
        ["Item", "Supplier", "Address", "Unit price", "On hand", "Status"],
        items.Select(i => Row(i, i.S("name"), i.S("supplierName"), i.S("supplierAddress"), Price(i), i.S("quantityOnHand"), i.B("isArchived") ? "Archived" : "Active")), height);

    private async Task InventoryOverview()
    {
        Section("Stock overview", "Available quantities and movement history. Stock is adjusted through audited receive, issue, correction and reconciliation operations.");
        var items = (await api.GetAsync("inventory/items?includeArchived=false")).A("items");
        var moves = (await api.GetAsync("inventory/movements?take=100")).A("movements");
        var issues = (await api.GetAsync("inventory/issues/open?take=100")).A("issues");
        var metrics = new WrapPanel();
        foreach (var (label, value) in new[] { ("Active products", items.Length.ToString()), ("Units on hand", items.Sum(i => i.D("quantityOnHand")).ToString("0")),
            ("Open issues loaded", issues.Length.ToString()), ("Estimated stock value", Json.Money(items.Sum(i => i.D("quantityOnHand") * i.D("unitPrice")))) })
        {
            var box = Ui.Card(Ui.Stack(Ui.Text(label, 13, Ui.Muted), Ui.Text(value, 23, Ui.Accent, true)));
            box.Width = 210; box.Margin = new Thickness(0, 0, 10, 12); metrics.Children.Add(box);
        }
        body.Children.Add(metrics);
        var inventory = ItemsTable(items, 250);
        Card(Ui.Row(Act("Receive stock", () => Receive(inventory.RequireSelection()), true),
            Act("Issue stock", () => Issue(inventory.RequireSelection())), Act("Item register", () => Go("Item register"))), inventory);
        var open = Table(["Item", "Recipient", "Effective issue", "Used", "Returned", "Remaining"],
            issues.Select(i => Row(i, i.P("item").S("name"), i.P("issue").S("recipientName"), i.S("effectiveQuantity"),
                i.S("usedQuantity"), i.S("returnedQuantity"), i.S("remainingQuantity"))), 260);
        Card(Ui.Text("Open stock issues", 18, Ui.Ink, true), Ui.Row(Act("Correct issue quantity", () => Correct(open.RequireSelection())),
            Act("Settle used / returned", () => Settle(open.RequireSelection()), true)), open);
        Card(Ui.Text("Recent movement ledger", 18, Ui.Ink, true), MovementTable(moves));
    }
    private string inventoryQuery = "";
    private bool archivedItems;
    private async Task InventoryItems()
    {
        Section("Inventory item register", "Create and edit product information separately from stock movement. Archived stock history is retained.");
        var q = Ui.Input(inventoryQuery); q.Width = 280;
        var archived = new CheckBox { Content = "Include archived", IsChecked = archivedItems, VerticalAlignment = VerticalAlignment.Center };
        Card(Ui.Row(q, archived, Act("Search server", async () =>
        { inventoryQuery = q.Text.Trim(); archivedItems = archived.IsChecked == true; await RenderPage(); }, true)));
        var data = await api.GetAsync($"inventory/items?includeArchived={archivedItems.ToString().ToLowerInvariant()}&q={Uri.EscapeDataString(inventoryQuery)}");
        var table = ItemsTable(data.A("items"), 410);
        Card(Ui.Row(Act("Add item", () => ItemEditor(default), true), Act("Edit item", () => ItemEditor(table.RequireSelection())),
            Act("Receive stock", () => Receive(table.RequireSelection())), Act("Issue stock", () => Issue(table.RequireSelection())),
            Act("Movement history", () => ItemHistory(table.RequireSelection()))),
            Ui.Row(Act("View product photo", () =>
            { var item = table.RequireSelection(); return PreviewImage($"inventory/items/{item.S("id")}/photo", item.S("name")); }), Act("Save product photo", () =>
            {
                var item = table.RequireSelection(); return SaveDownload($"inventory/items/{item.S("id")}/photo", item.S("name") + ".jpg");
            }), Act("Save supplier business card", () =>
            {
                var item = table.RequireSelection(); if (!item.P("businessCardUrl").Exists()) throw new InvalidOperationException("No business card attached.");
                return SaveDownload($"inventory/items/{item.S("id")}/business-card", "business-card.jpg");
            }),
            Act("Restore archived item", async () =>
            {
                var item = table.RequireSelection(); if (!item.B("isArchived")) throw new InvalidOperationException("Select an archived item.");
                if (Confirm("Restore item to active inventory?")) await Change(() => api.PostAsync($"inventory/items/{item.S("id")}/restore"));
            }),
            Act("Delete / archive item", async () =>
            {
                var item = table.RequireSelection(); if (Confirm("Remove selected item? The server permanently deletes unused zero-stock items and archives eligible items with history. Outstanding stock/issues must be cleared."))
                {
                    var result = await api.DeleteAsync($"inventory/items/{item.S("id")}");
                    MessageBox.Show(this, result.B("archived") ? "Item archived; history retained." : "Item deleted.", Title);
                    await Reload();
                }
            }, danger: true)), table);
    }
    private async Task ItemEditor(JsonElement item)
    {
        if (item.B("isArchived")) throw new InvalidOperationException("Restore an archived item before editing.");
        var supplierRows = (await api.GetAsync("inventory/suppliers?take=500")).A("suppliers");
        var f = new FormDialog(this, item.Exists() ? "Edit product" : "Create product", "Use an existing supplier or enter a new supplier name and address.");
        var name = f.TextField("Product name", item.S("name")); var price = f.TextField("Unit price (BDT)", item.S("unitPrice"));
        var supplier = f.ChoiceField("Existing supplier", supplierRows.Select(s => new Choice(s.S("id"), s.S("name") + " · " + s.S("address"))), item.S("supplierId"), true);
        var shopName = f.TextField("New supplier name (if no existing supplier)", item.S("supplierName"));
        var shopAddress = f.TextField("New supplier address (if no existing supplier)", item.S("supplierAddress"));
        var quantity = item.Exists() ? new TextBox { Text = "0" } : f.TextField("Opening stock (whole units)", "0");
        var photo = f.FileField(item.Exists() ? "Replacement photo (optional)" : "Product photo (required)", Ui.ImageFilter);
        var card = f.FileField("Supplier business card (optional)", Ui.ImageFilter);
        var remove = f.Field("Remove existing business card", new CheckBox { IsEnabled = item.Exists() });
        if (!f.Confirm(() => !item.Exists() && photo.Text == "" ? "Choose a product photo." :
            card.Text != "" && remove.IsChecked == true ? "Choose replacement or removal, not both." : null)) return;
        var fields = new Dictionary<string, string> { ["name"] = Ui.Req(name.Text, "product name") };
        if (price.Text.Trim() != "") fields["unitPrice"] = Ui.Number(price.Text, "unit price").ToString(CultureInfo.InvariantCulture);
        if (supplier.Value() != "") fields["supplierId"] = supplier.Value();
        else { fields["shopName"] = Ui.Req(shopName.Text, "supplier name"); fields["shopAddress"] = Ui.Req(shopAddress.Text, "supplier address"); }
        if (!item.Exists()) fields["initialQuantity"] = Ui.Integer(quantity.Text, "opening quantity").ToString(CultureInfo.InvariantCulture);
        else { fields["rowVersion"] = item.S("rowVersion"); fields["removeBusinessCard"] = (remove.IsChecked == true).ToString().ToLowerInvariant(); }
        await Change(() => api.MultipartAsync(item.Exists() ? HttpMethod.Put : HttpMethod.Post,
            item.Exists() ? $"inventory/items/{item.S("id")}" : "inventory/items", fields,
            [new Upload("photo", photo.Text), new Upload("businessCard", card.Text)]));
    }
    private async Task Receive(JsonElement item)
    {
        if (item.B("isArchived")) throw new InvalidOperationException("Restore this product first.");
        var f = new FormDialog(this, "Receive stock", item.S("name"), "Receive");
        var qty = f.TextField("Quantity", "1"); var reason = f.TextField("Reason");
        if (!f.Confirm()) return;
        var quantity = Ui.Integer(qty.Text, "quantity", 1); var note = Ui.Optional(reason.Text);
        await StockCommand($"inventory/items/{item.S("id")}/stock/receive", new { quantity, reason = note },
            requestId => new { quantity, reason = note, requestId });
    }
    private async Task Issue(JsonElement item)
    {
        if (item.B("isArchived")) throw new InvalidOperationException("Restore this product first.");
        var f = new FormDialog(this, "Issue stock", $"{item.S("name")} · {item.S("quantityOnHand")} available", "Issue");
        var qty = f.TextField("Quantity", "1"); var recipient = f.TextField("Recipient name"); var reason = f.TextField("Reason");
        if (!f.Confirm()) return;
        var quantity = Ui.Integer(qty.Text, "quantity", 1); var recipientName = Ui.Req(recipient.Text, "recipient name"); var note = Ui.Optional(reason.Text);
        await StockCommand($"inventory/items/{item.S("id")}/stock/issues", new { quantity, recipientName, reason = note },
            requestId => new { quantity, recipientName, reason = note, requestId });
    }
    private async Task Correct(JsonElement issue)
    {
        var f = new FormDialog(this, "Correct issue quantity", $"{issue.P("item").S("name")} · Original issue history is retained.", "Correct");
        var target = f.TextField("Corrected total quantity", issue.S("effectiveQuantity")); var reason = f.TextField("Correction reason");
        if (!f.Confirm()) return;
        var targetQuantity = Ui.Integer(target.Text, "target quantity"); var note = Ui.Req(reason.Text, "reason");
        await StockCommand($"inventory/issues/{issue.P("issue").S("id")}/correct", new { targetQuantity, reason = note },
            requestId => new { targetQuantity, reason = note, requestId });
    }
    private async Task Settle(JsonElement issue)
    {
        var f = new FormDialog(this, "Reconcile issue", $"Remaining: {issue.S("remainingQuantity")} units. Used units are consumed; returned units go back into stock.", "Settle");
        var used = f.TextField("Newly used units", "0"); var returned = f.TextField("Newly returned units", "0"); var reason = f.TextField("Reason");
        if (!f.Confirm()) return;
        var usedQuantity = Ui.Integer(used.Text, "used quantity"); var returnedQuantity = Ui.Integer(returned.Text, "returned quantity");
        if (usedQuantity + returnedQuantity <= 0 || usedQuantity + returnedQuantity > issue.D("remainingQuantity"))
            throw new InvalidOperationException("Reconcile at least one and no more than the remaining units.");
        var note = Ui.Optional(reason.Text);
        await StockCommand($"inventory/issues/{issue.P("issue").S("id")}/settle", new { usedQuantity, returnedQuantity, reason = note },
            requestId => new { usedQuantity, returnedQuantity, reason = note, requestId });
    }
    private TableView MovementTable(IEnumerable<JsonElement> moves) => Table(["Date", "Item", "Type", "Quantity", "Stock delta", "Recipient", "Reason", "Actor"],
        moves.Select(m => Row(m, Json.Timestamp(m.S("createdAtUtc")), m.S("itemName"), m.S("type"), m.S("quantity"), m.S("stockDelta"), m.S("recipientName"), m.S("reason"), m.S("actorName"))), 315);
    private async Task ItemHistory(JsonElement item)
    {
        var moves = await api.GetAsync($"inventory/movements?itemId={item.S("id")}&take=100");
        var f = new FormDialog(this, "Movement history", item.S("name"), "Close", 960);
        f.Field("Recent movements", MovementTable(moves.A("movements"))); f.Confirm();
    }
    private string supplierQuery = "", supplierStockFilter = "all";
    private async Task Suppliers()
    {
        Section("Supplier directory", "Linked product profiles, available units and estimated inventory values.");
        var q = Ui.Input(supplierQuery); q.Width = 270;
        var stock = Ui.Combo(Ui.Choices("all", "in-stock", "out-of-stock", "archived", "no-active-products"), supplierStockFilter);
        Card(Ui.Row(q, stock, Act("Search", async () => { supplierQuery = q.Text.Trim(); supplierStockFilter = stock.Value(); await RenderPage(); }, true)));
        var data = await api.GetAsync($"inventory/suppliers?take=500&q={Uri.EscapeDataString(supplierQuery)}&stock={supplierStockFilter}");
        var list = Table(["Name", "Address", "Products", "Units", "Stock value", "Unpriced items"],
            data.A("suppliers").Select(s => Row(s, s.S("name"), s.S("address"), s.S("productCount"), s.S("unitsOnHand"),
                Json.Money(s.D("estimatedStockValue")), s.S("unpricedProductCount"))), 390);
        Card(Ui.Row(Act("New supplier", () => SupplierEditor(default), true), Act("Edit supplier", () => SupplierEditor(list.RequireSelection())),
            Act("View products", () => SupplierProducts(list.RequireSelection())), Act("Delete unused supplier", async () =>
            {
                var s = list.RequireSelection(); if (Confirm("Permanently remove this supplier? The server rejects deletion if products or history reference it."))
                    await Change(() => api.DeleteAsync($"inventory/suppliers/{s.S("id")}"));
            }, danger: true)), list);
    }
    private async Task SupplierEditor(JsonElement supplier)
    {
        var f = new FormDialog(this, supplier.Exists() ? "Edit supplier" : "New supplier");
        var name = f.TextField("Supplier name", supplier.S("name")); var address = f.TextField("Address", supplier.S("address"), true);
        if (!f.Confirm()) return;
        var input = new { name = Ui.Req(name.Text, "name"), address = Ui.Req(address.Text, "address"), rowVersion = Ui.Optional(supplier.S("rowVersion")) };
        await Change(() => supplier.Exists() ? api.PutAsync($"inventory/suppliers/{supplier.S("id")}", input) : api.PostAsync("inventory/suppliers", input));
    }
    private async Task SupplierProducts(JsonElement supplier)
    {
        var data = await api.GetAsync($"inventory/suppliers/{supplier.S("id")}?filter=all&take=500");
        var f = new FormDialog(this, supplier.S("name"), supplier.S("address"), "Close", 950);
        f.Field("All linked products", ItemsTable(data.A("items"), 400)); f.Confirm();
    }
}
