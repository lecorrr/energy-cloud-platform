# It counts what everything in this subscription costs: something that has lost its tag costs money too. The numbers are
# up to a day old, so this is the last net and not the first. The first is that an evening ends.
resource "azurerm_consumption_budget_subscription" "month" {
  name            = local.name
  subscription_id = data.azurerm_subscription.current.id
  amount          = var.month_usd
  time_grain      = "Monthly"

  time_period {
    start_date = formatdate("YYYY-MM-01'T'00:00:00Z", plantimestamp())
  }

  dynamic "notification" {
    for_each = [["Actual", 30], ["Actual", 60], ["Actual", 100], ["Forecasted", 100]]

    content {
      threshold_type = notification.value[0]
      threshold      = notification.value[1]
      operator       = "GreaterThan"
      contact_emails = [var.alarm_email]
    }
  }

  # It begins with the month in which it was made.
  lifecycle {
    ignore_changes = [time_period]
  }
}
