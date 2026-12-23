--99608 狭苦しい拷問部屋 (Cramped Torture Room)
local s,id=GetID()
function s.initial_effect(c)
	--① Target 2 monsters on the field -> banish them until the End Phase
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,0))
	e1:SetCategory(CATEGORY_REMOVE)
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetProperty(EFFECT_FLAG_CARD_TARGET)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetTarget(s.target)
	e1:SetOperation(s.activate)
	c:RegisterEffect(e1)
end

function s.target(e,tp,eg,ep,ev,re,r,rp,chk,chkc)
	if chkc then return chkc:IsLocation(LOCATION_MZONE) and chkc:IsAbleToRemove() end
	if chk==0 then return Duel.IsExistingTarget(Card.IsAbleToRemove,tp,LOCATION_MZONE,LOCATION_MZONE,2,nil) end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_REMOVE)
	local g=Duel.SelectTarget(tp,Card.IsAbleToRemove,tp,LOCATION_MZONE,LOCATION_MZONE,2,2,nil)
	Duel.SetOperationInfo(0,CATEGORY_REMOVE,g,2,0,0)
end
function s.activate(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local g=Duel.GetChainInfo(0,CHAININFO_TARGET_CARDS):Filter(Card.IsRelateToEffect,nil,e)
	if #g==0 then return end
	if Duel.Remove(g,0,REASON_EFFECT+REASON_TEMPORARY)>0 then
		local og=Duel.GetOperatedGroup():Filter(Card.IsLocation,nil,LOCATION_REMOVED)
		if #og>0 then
			og:KeepAlive()
			local fid=c:GetFieldID()
			for tc in aux.Next(og) do
				tc:RegisterFlagEffect(id,RESET_EVENT+RESETS_STANDARD+RESET_PHASE+PHASE_END,0,1,fid)
			end
			local e1=Effect.CreateEffect(c)
			e1:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
			e1:SetCode(EVENT_PHASE+PHASE_END)
			e1:SetCountLimit(1)
			e1:SetLabel(fid)
			e1:SetLabelObject(og)
			e1:SetCondition(s.retcon)
			e1:SetOperation(s.retop)
			e1:SetReset(RESET_PHASE+PHASE_END)
			Duel.RegisterEffect(e1,tp)
			-- Generic rewrite (JP 99608 L169-187): pass the two banished monsters as explicit distinct pair (doer=penis/first, target=female/second) with counters=1 (penetration) or 2 (F/F caress); skip genderless or M/M pairs.
			if #og>=2 then
				local tc1=og:GetFirst()
				local tc2=og:GetNext()
				local g1,g2=Era.Gender(tc1),Era.Gender(tc2)
				if g1~=ERA_GENDER_NONE and g2~=ERA_GENDER_NONE and not (g1==ERA_GENDER_MALE and g2==ERA_GENDER_MALE) then
					local p1=(g1==ERA_GENDER_MALE or g1==ERA_GENDER_FUTANARI)
					local p2=(g2==ERA_GENDER_MALE or g2==ERA_GENDER_FUTANARI)
					local f1=(g1==ERA_GENDER_FEMALE or g1==ERA_GENDER_FUTANARI)
					local f2=(g2==ERA_GENDER_FEMALE or g2==ERA_GENDER_FUTANARI)
					if p1 and f2 then
						Era.Trigger(c,"cramped",tc2,1,tc1)
					elseif p2 and f1 then
						Era.Trigger(c,"cramped",tc1,1,tc2)
					elseif f1 and f2 then
						Era.Trigger(c,"cramped",tc2,2,tc1)
					end
				end
			end
		end
	end
end
function s.retfilter(c,fid)
	return c:GetFlagEffectLabel(id)==fid
end
function s.retcon(e,tp,eg,ep,ev,re,r,rp)
	local g=e:GetLabelObject()
	if not g:IsExists(s.retfilter,1,nil,e:GetLabel()) then
		g:DeleteGroup()
		e:Reset()
		return false
	end
	return true
end
function s.retop(e,tp,eg,ep,ev,re,r,rp)
	local g=e:GetLabelObject():Filter(s.retfilter,nil,e:GetLabel())
	for tc in aux.Next(g) do
		Duel.ReturnToField(tc)
	end
	e:GetLabelObject():DeleteGroup()
end
