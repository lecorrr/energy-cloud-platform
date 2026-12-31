output "evening_client_id" {
  description = "What the pipeline signs in as"
  value       = azurerm_user_assigned_identity.evening.client_id
}
