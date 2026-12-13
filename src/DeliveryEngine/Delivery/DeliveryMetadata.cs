namespace DeliveryEngine.Delivery
// Метки, по которым коммит и PR связываются с задачей. по ID!
{
    public static class DeliveryMetadata
    {
        public const string TrailerKey = "Delivery-Task";

        // Прочитать: git log --format="%(trailers:key=Delivery-Task,valueonly)"
        public static string CommitTrailer(string taskId) => $"{TrailerKey}: {taskId}";

        // Текст задачи не меняется, дополняется доп.меткой 
        public static string AppendToPullRequestBody(string body, string taskId)
        {
            var footer = $"<!-- {CommitTrailer(taskId)} -->\n_Delivered by GitHub Delivery Engine, task `{taskId}`._";

            return string.IsNullOrWhiteSpace(body)
                ? footer
                : $"{body.TrimEnd()}\n\n---\n{footer}";
        }
    }
}
