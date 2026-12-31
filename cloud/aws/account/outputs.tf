output "evening_role" {
  description = "What the pipeline signs in as"
  value       = aws_iam_role.evening.arn
}
