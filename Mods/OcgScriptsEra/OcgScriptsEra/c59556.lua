-- Negustar Caam
local s,id=GetID()
local N=Era.Negustar
function s.initial_effect(c)
	N.xyz(c,4,39553,TYPE_TRAP,EVENT_SPSUMMON_SUCCESS,function(tc)
		return tc:IsFaceup() and tc:IsCode(41816)
	end)
	N.ignition(c,CATEGORY_REMOVE+CATEGORY_DRAW,s.valid,s.banish,false)
end
function s.valid(e,tp)
	return Duel.IsExistingMatchingCard(Card.IsAbleToRemove,tp,0,LOCATION_MZONE,1,nil)
end
function s.banish(e,tp)
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_REMOVE)
	local tc=Duel.SelectMatchingCard(tp,Card.IsAbleToRemove,tp,0,LOCATION_MZONE,1,1,nil):GetFirst()
	if not tc then return end
	if not Era.IsFemale(tc) then
		Duel.Remove(tc,POS_FACEUP,REASON_EFFECT)
		return
	end
	if Duel.Remove(tc,0,REASON_EFFECT+REASON_TEMPORARY)==0 or not tc:IsLocation(LOCATION_REMOVED) then return end
	local fid=tc:GetFieldID()
	local back=Effect.CreateEffect(e:GetHandler())
	back:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
	back:SetCode(EVENT_PHASE+PHASE_END)
	back:SetCountLimit(1)
	back:SetOperation(function()
		if tc:IsLocation(LOCATION_REMOVED) and tc:GetFieldID()==fid then Duel.ReturnToField(tc) end
	end)
	back:SetReset(RESET_PHASE+PHASE_END)
	Duel.RegisterEffect(back,tp)
	Duel.BreakEffect()
	Duel.Draw(tp,1,REASON_EFFECT)
end
