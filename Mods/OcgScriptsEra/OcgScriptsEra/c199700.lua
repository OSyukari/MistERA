local s,id,T=c199700,199700,Era.Tentacle
function s.initial_effect(c)
	-- The printed Effect bit loads this script. Living Vine is a Normal Monster in play.
	local normal=Effect.CreateEffect(c)
	normal:SetType(EFFECT_TYPE_SINGLE)
	normal:SetCode(EFFECT_CHANGE_TYPE)
	normal:SetProperty(EFFECT_FLAG_CANNOT_DISABLE+EFFECT_FLAG_UNCOPYABLE)
	normal:SetValue(TYPE_MONSTER+TYPE_NORMAL)
	c:RegisterEffect(normal)
	T.effect(c,1,EFFECT_TYPE_IGNITION,nil,LOCATION_HAND,T.self,T.canSelf,
		function(e,tp) return Duel.IsExistingMatchingCard(Era.FemaleFilter,tp,LOCATION_MZONE,0,1,nil) end)
	T.effect(c,2,T.forced,EVENT_DRAW,LOCATION_HAND,s.loss,nil,function(e,tp,eg) return eg:IsContains(e:GetHandler()) end,nil,EFFECT_FLAG_DELAY,false)
	local ep=Effect.CreateEffect(c)
	ep:SetType(T.forced)
	ep:SetCode(EVENT_PHASE+PHASE_END)
	ep:SetRange(LOCATION_HAND)
	ep:SetCountLimit(1)
	ep:SetOperation(s.loss)
	c:RegisterEffect(ep)
	local bp=ep:Clone()
	bp:SetCode(EVENT_PHASE+PHASE_BATTLE_START)
	bp:SetRange(LOCATION_MZONE)
	bp:SetOperation(s.burst)
	c:RegisterEffect(bp)
end
function s.loss(e,tp)
	local c=e:GetHandler()
	if not c:IsRelateToEffect(e) or not c:IsLocation(LOCATION_HAND) then return end
	Duel.ConfirmCards(1-tp,c)
	Duel.SetLP(tp,math.max(0,Duel.GetLP(tp)-200))
	Era.Trigger(c,"vine_loss",nil,500)
end
function s.burst(e,tp)
	local c=e:GetHandler()
	if not c:IsRelateToEffect(e) or Duel.Destroy(c,REASON_EFFECT)==0 then return end
	local g=Duel.GetMatchingGroup(Era.FemaleFilter,tp,LOCATION_MZONE,0,nil)
	if #g>0 then Duel.ChangePosition(g,POS_FACEUP_ATTACK) end
	if Duel.IsPlayerCanDraw(tp,2) and Duel.SelectYesNo(tp,aux.Stringid(id,2)) then Duel.Draw(tp,2,REASON_EFFECT) end
end
