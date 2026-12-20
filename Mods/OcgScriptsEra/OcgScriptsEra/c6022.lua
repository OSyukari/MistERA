-- Tea Party Pater Faction Mika
local s,id=GetID()
local tr=Era.Trinity
function s.initial_effect(c)
	tr.tea(c)
	local e=Effect.CreateEffect(c)
	e:SetType(EFFECT_TYPE_SINGLE)
	e:SetProperty(EFFECT_FLAG_SINGLE_RANGE)
	e:SetCode(EFFECT_IMMUNE_EFFECT)
	e:SetRange(LOCATION_MZONE)
	e:SetValue(function(e,re) return re:GetOwner()~=e:GetHandler() and re:IsActiveType(TYPE_MONSTER) end)
	c:RegisterEffect(e)
	local a=e:Clone()
	a:SetCode(EFFECT_UPDATE_ATTACK)
	a:SetValue(function(e) return 500*tr.types(e:GetHandlerPlayer(),true) end)
	c:RegisterEffect(a)
	c:RegisterEffect(tr.effect(c,2,EFFECT_TYPE_QUICK_O,EVENT_FREE_CHAIN,LOCATION_SZONE,s.deploy,s.canDeploy,nil,s.discard,EFFECT_FLAG_IGNORE_IMMUNE))
	local h=tr.effect(c,3,tr.watch,EVENT_PHASE+PHASE_END,LOCATION_MZONE,s.move,s.canMove,nil,nil,0,false)
	h:SetCountLimit(1)
	c:RegisterEffect(h)
end
function s.discard(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(Card.IsDiscardable,tp,LOCATION_HAND,0,1,nil) end
	Duel.DiscardHand(tp,Card.IsDiscardable,1,1,REASON_COST+REASON_DISCARD)
end
function s.canDeploy(e,tp)
	return Duel.GetLocationCount(tp,LOCATION_MZONE)>0 and e:GetHandler():IsCanBeSpecialSummoned(e,0,tp,false,true)
		and Duel.IsExistingMatchingCard(Card.IsAbleToGrave,tp,LOCATION_ONFIELD,LOCATION_ONFIELD,1,e:GetHandler())
end
function s.deploy(e,tp)
	local c=e:GetHandler()
	if c:IsRelateToEffect(e) and Duel.SpecialSummon(c,0,tp,tp,false,true,POS_FACEUP)>0 then
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TOGRAVE)
		local g=Duel.SelectMatchingCard(tp,Card.IsAbleToGrave,tp,LOCATION_ONFIELD,LOCATION_ONFIELD,1,1,c)
		if #g>0 then Duel.SendtoGrave(g,REASON_EFFECT) end
	end
end
function s.canMove(e,tp) return Duel.GetTurnPlayer()==tp and Duel.GetLocationCount(tp,LOCATION_SZONE)>0 end
function s.move(e,tp)
	if e:GetHandler():IsRelateToEffect(e) then tr.place(e:GetHandler(),tp) end
end
