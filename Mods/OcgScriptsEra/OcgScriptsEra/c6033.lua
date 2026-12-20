-- Prefect Team Ako
local s,G=c6033,Era.Gehenna
function s.initial_effect(c)
	c:EnableReviveLimit()
	aux.AddXyzProcedure(c,nil,6,2)
	G.effect(c,1,EFFECT_TYPE_IGNITION,nil,LOCATION_MZONE,CATEGORY_SEARCH+CATEGORY_TOHAND,
		nil,G.detach,s.target,s.search)
	G.effect(c,2,EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_O,EVENT_SPSUMMON_SUCCESS,LOCATION_MZONE,nil,
		function(e,tp,eg) return eg:IsExists(s.hina,1,nil,tp) end,nil,nil,s.awaken,EFFECT_FLAG_DELAY)
	G.effect(c,3,EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_O,EVENT_SPSUMMON_SUCCESS,LOCATION_MZONE,nil,
		function(e,tp,eg) return eg:IsExists(Card.IsControler,1,nil,1-tp) end,G.detach,s.locktg,s.lock)
end
function s.filter(c)
	return G.st(c) and c:IsAbleToHand()
end
function s.target(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(s.filter,tp,LOCATION_DECK,0,1,nil) end
	Duel.SetOperationInfo(0,CATEGORY_TOHAND,nil,1,tp,LOCATION_DECK)
end
function s.search(e,tp)
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_ATOHAND)
	local g=Duel.SelectMatchingCard(tp,s.filter,tp,LOCATION_DECK,0,1,1,nil)
	if #g>0 and Duel.SendtoHand(g,nil,REASON_EFFECT)>0 then Duel.ConfirmCards(1-tp,g) end
end
function s.hina(c,tp)
	return c:IsControler(tp) and c:IsCode(6034)
end
function s.awaken(e,tp)
	local c=e:GetHandler()
	if c:IsRelateToEffect(e) and Era.AddXyzMaterial(c,tp,1)>0 then
		c:RegisterFlagEffect(6033,RESET_EVENT+RESETS_STANDARD,EFFECT_FLAG_CLIENT_HINT,1,0,aux.Stringid(6033,2))
	end
end
function s.locktg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return true end
	local g=eg:Filter(Card.IsControler,nil,1-tp)
	for tc in aux.Next(g) do tc:CreateEffectRelation(e) end
end
function s.lock(e,tp,eg)
	local c=e:GetHandler()
	for tc in aux.Next(eg) do
		if tc:IsFaceup() and tc:IsRelateToEffect(e) and not tc:IsImmuneToEffect(e) then
			for _,code in ipairs({EFFECT_CANNOT_BE_FUSION_MATERIAL,EFFECT_CANNOT_BE_SYNCHRO_MATERIAL,
				EFFECT_CANNOT_BE_XYZ_MATERIAL,EFFECT_CANNOT_BE_LINK_MATERIAL,EFFECT_CANNOT_BE_RITUAL_MATERIAL}) do
				G.single(tc,c,code,1)
			end
			if c:GetFlagEffect(6033)>0 then
				G.single(tc,c,EFFECT_DISABLE)
				G.single(tc,c,EFFECT_DISABLE_EFFECT)
			end
			tc:ReleaseEffectRelation(e)
		end
	end
end
