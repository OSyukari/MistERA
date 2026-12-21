--EcM Preparation (79723)
local s,id=GetID()
function s.initial_effect(c)
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,0))
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetTarget(s.target)
	e1:SetOperation(s.activate)
	c:RegisterEffect(e1)
end
function s.desfilter(c)
	return c:IsFaceup() and Era.EcM.IsMonsterCard(c) and c:IsDestructable()
end
function s.thfilter(c)
	return c:IsFaceup() and Era.EcM.IsPendulum(c) and c:IsAbleToHand()
end
function s.target(e,tp,eg,ep,ev,re,r,rp,chk)
	local b1=true
	local b2=Duel.IsExistingMatchingCard(s.desfilter,tp,LOCATION_ONFIELD,0,1,nil)
	local b3=Duel.IsExistingMatchingCard(Card.IsDiscardable,tp,LOCATION_HAND,0,1,e:GetHandler())
		and Duel.IsExistingMatchingCard(s.thfilter,tp,LOCATION_EXTRA,0,2,nil)
	if chk==0 then return b1 or b2 or b3 end
	local ops={}
	local opval={}
	if b1 then ops[#ops+1]=aux.Stringid(id,1); opval[#opval+1]=1 end
	if b2 then ops[#ops+1]=aux.Stringid(id,2); opval[#opval+1]=2 end
	if b3 then ops[#ops+1]=aux.Stringid(id,3); opval[#opval+1]=3 end
	local sel=Duel.SelectOption(tp,table.unpack(ops))
	local mode=opval[sel+1]
	e:SetLabel(mode)
	if mode==2 then
		e:SetCategory(CATEGORY_DESTROY)
		Duel.SetOperationInfo(0,CATEGORY_DESTROY,nil,1,tp,LOCATION_ONFIELD)
	elseif mode==3 then
		e:SetCategory(CATEGORY_HANDES+CATEGORY_TOHAND)
		Duel.SetOperationInfo(0,CATEGORY_TOHAND,nil,2,tp,LOCATION_EXTRA)
	else
		e:SetCategory(0)
	end
end
function s.activate(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local mode=e:GetLabel()
	if mode==1 then
		--Drink: next battle damage and next effect damage each become 0 this turn
		Era.NotifyCards(tp)
		Stage.Notify("duel:79723:drink",tp,0,0,0)
		local e1=Effect.CreateEffect(c)
		e1:SetType(EFFECT_TYPE_FIELD)
		e1:SetCode(EFFECT_CHANGE_DAMAGE)
		e1:SetProperty(EFFECT_FLAG_PLAYER_TARGET)
		e1:SetTargetRange(1,0)
		e1:SetValue(function(eff,re2,val,r2,rp2,rc2)
			if val<=0 then return val end
			if (r2&REASON_BATTLE)~=0 and Duel.GetFlagEffect(tp,id+1)==0 then
				Duel.RegisterFlagEffect(tp,id+1,RESET_PHASE+PHASE_END,0,1)
				return 0
			end
			if (r2&REASON_EFFECT)~=0 and Duel.GetFlagEffect(tp,id+2)==0 then
				Duel.RegisterFlagEffect(tp,id+2,RESET_PHASE+PHASE_END,0,1)
				return 0
			end
			return val
		end)
		e1:SetReset(RESET_PHASE+PHASE_END)
		Duel.RegisterEffect(e1,tp)
	elseif mode==2 then
		--Condom: destroy 1 EcM Monster Card -> opponent cannot activate cards/effects during Battle Phase
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_DESTROY)
		local dg=Duel.SelectMatchingCard(tp,s.desfilter,tp,LOCATION_ONFIELD,0,1,1,nil)
		local dc=dg:GetFirst()
		if dc and Duel.Destroy(dc,REASON_EFFECT)>0 then
			Era.NotifyCards(tp,nil,{dc})
			Stage.Notify("duel:79723:condom",tp,0,0,1,Era.OriginOwner(dc),Era.OriginCode(dc))
			local e1=Effect.CreateEffect(c)
			e1:SetType(EFFECT_TYPE_FIELD)
			e1:SetProperty(EFFECT_FLAG_PLAYER_TARGET)
			e1:SetCode(EFFECT_CANNOT_ACTIVATE)
			e1:SetTargetRange(0,1)
			e1:SetCondition(function() return Duel.IsBattlePhase() end)
			e1:SetValue(1)
			e1:SetReset(RESET_PHASE+PHASE_END)
			Duel.RegisterEffect(e1,tp)
		end
	elseif mode==3 then
		--Lotion: discard 1 -> add 2 face-up EcM P-Monsters from Extra Deck to hand
		if Duel.DiscardHand(tp,Card.IsDiscardable,1,1,REASON_EFFECT+REASON_DISCARD)>0 then
			Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_ATOHAND)
			local g=Duel.SelectMatchingCard(tp,s.thfilter,tp,LOCATION_EXTRA,0,2,2,nil)
			if #g>0 then
				Duel.SendtoHand(g,nil,REASON_EFFECT)
				Duel.ConfirmCards(1-tp,g)
			end
		end
	end
end
