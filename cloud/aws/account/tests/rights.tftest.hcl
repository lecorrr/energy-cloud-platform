# Amazon is never asked. Its answers are invented, and the question is what we would let the pipeline do.
mock_provider "aws" {
  mock_data "aws_caller_identity" {
    defaults = { account_id = "123456789012" }
  }

  mock_resource "aws_iam_role" {
    defaults = { arn = "arn:aws:iam::123456789012:role/some-role" }
  }
}

variables {
  repository  = "somebody@1/a-repository@2"
  alarm_email = "somebody@example.com"
}

run "rights" {
  assert {
    condition = jsondecode(aws_iam_role.evening.assume_role_policy).Statement[0].Condition == {
      StringEquals = {
        "token.actions.githubusercontent.com:aud" = "sts.amazonaws.com"
        "token.actions.githubusercontent.com:sub" = "repo:somebody@1/a-repository@2:environment:aws"
      }
    }
    error_message = "Somebody other than a job of this repository in the environment aws can start an evening."
  }

  # Whoever may write a role or a policy can give themselves every other right.
  assert {
    condition = toset(flatten([
      for statement in jsondecode(aws_iam_role_policy.evening.policy).Statement :
      [for action in flatten([statement.Action]) : action if startswith(action, "iam:") || action == "*"]
    ])) == toset(["iam:CreateServiceLinkedRole", "iam:GetRole", "iam:PassRole"])
    error_message = "The pipeline can do more to the rights in this account than an evening needs."
  }

  assert {
    condition = alltrue(flatten([
      for statement in jsondecode(aws_iam_role_policy.evening.policy).Statement :
      [for resource in flatten([statement.Resource]) : startswith(resource, "arn:aws:s3:::energy-cloud-123456789012")]
      if anytrue([for action in flatten([statement.Action]) : startswith(action, "s3:")])
    ]))
    error_message = "The pipeline can see a bucket that is not ours."
  }

  assert {
    condition = anytrue([
      for statement in jsondecode(aws_iam_role_policy.evening.policy).Statement :
      statement.Effect == "Deny" && contains(flatten([statement.Action]), "ec2:TerminateInstances") &&
      can(statement.Condition.StringNotEquals["aws:ResourceTag/lifetime"])
    ])
    error_message = "The pipeline can delete a machine that has nothing to do with an evening."
  }

  assert {
    condition     = !strcontains(aws_iam_role_policy.evening.policy, "account.tfstate")
    error_message = "The pipeline can write the state that its own rights are made from."
  }
}

run "names_can_be_given_away" {
  command = plan

  variables {
    repository = "somebody/a-repository"
  }

  expect_failures = [var.repository]
}
