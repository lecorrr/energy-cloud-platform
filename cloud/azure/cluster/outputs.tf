output "address" {
  description = "Where the Kubernetes API answers"
  value       = "https://${azurerm_kubernetes_cluster.evening.fqdn}:443"
}

output "authority" {
  description = "Who has signed the certificate of the Kubernetes API"
  # Terraform hides everything that comes with a kubeconfig. This part is public.
  value = nonsensitive(azurerm_kubernetes_cluster.evening.kube_config[0].cluster_ca_certificate)
}

output "registry" {
  description = "Where the images go"
  value       = "${azurerm_container_registry.evening.login_server}/${local.name}"
}

output "outside" {
  description = "The public address of the outside world"
  value       = azurerm_public_ip.outside.ip_address
}

# The rest is what two of our charts have to know, and nobody knew before this cluster was made.

output "machines" {
  description = "For deploy/platform/machines"
  value       = { types = local.settings.machine_types }
}

output "energy" {
  description = "For deploy/energy"
  value = {
    push = {
      url  = "http://${azurerm_network_interface.outside.private_ip_address}:8080"
      cidr = "${azurerm_network_interface.outside.private_ip_address}/32"
    }
    kubernetesApi = { cidrs = azurerm_subnet.api.address_prefixes }
  }
}
