# It counts what everything in this account costs before credits: a machine that has lost its tag costs money too. The
# numbers are up to a day old, so this is the last net and not the first. The first is that an evening ends.
resource "aws_budgets_budget" "month" {
  name         = "energy-cloud"
  budget_type  = "COST"
  time_unit    = "MONTHLY"
  limit_amount = var.month_usd
  limit_unit   = "USD"

  cost_types {
    include_credit = false
    include_refund = false
  }

  dynamic "notification" {
    for_each = [["ACTUAL", 30], ["ACTUAL", 60], ["ACTUAL", 100], ["FORECASTED", 100]]

    content {
      notification_type          = notification.value[0]
      threshold                  = notification.value[1]
      threshold_type             = "PERCENTAGE"
      comparison_operator        = "GREATER_THAN"
      subscriber_email_addresses = [var.alarm_email]
    }
  }
}
