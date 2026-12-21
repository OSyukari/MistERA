--79655 洗脳改変 (Brainwash Alteration)
local s,id=GetID()
function s.initial_effect(c)
	--① OPT on activation: optionally add 1 "Change of Heart (ERA)" (79610), "Change of Heart" (4031928), "Brain Control" (87910978), or "Mind Control" (37520316) from GY to hand
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,0))
	e1:SetCategory(CATEGORY_TOHAND)
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetCountLimit(1,id+EFFECT_COUNT_CODE_OATH)
	e1:SetOperation(s.activate)
	c:RegisterEffect(e1)
	--② Continuous: female monsters you control cannot have their control switched back and stay permanently under your control (cancels End Phase return flags such as 79610)
	local e2=Effect.CreateEffect(c)
	e2:SetType(EFFECT_TYPE_FIELD)
	e2:SetCode(EFFECT_CANNOT_CHANGE_CONTROL)
	e2:SetRange(LOCATION_SZONE)
	e2:SetTargetRange(LOCATION_MZONE,0)
	e2:SetTarget(s.keepfilter)
	c:RegisterEffect(e2)
	Era.ContinuousTouch(c,e2)
	local e3=Effect.CreateEffect(c)
	e3:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
	e3:SetCode(EVENT_ADJUST)
	e3:SetRange(LOCATION_SZONE)
	e3:SetOperation(s.adjop)
	c:RegisterEffect(e3)
end

function s.thfilter(c)
	return c:IsCode(79610,4031928,87910978,37520316) and c:IsAbleToHand()
end
function s.activate(e,tp,eg,ep,ev,re,r,rp)
	if not e:GetHandler():IsRelateToEffect(e) then return end
	local g=Duel.GetMatchingGroup(aux.NecroValleyFilter(s.thfilter),tp,LOCATION_GRAVE,0,nil)
	if #g>0 and Duel.SelectYesNo(tp,aux.Stringid(id,1)) then
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_ATOHAND)
		local sg=g:Select(tp,1,1,nil)
		Duel.SendtoHand(sg,nil,REASON_EFFECT)
		Duel.ConfirmCards(1-tp,sg)
	end
end

function s.keepfilter(e,c)
	return c:IsFaceup() and Era.IsFemale(c)
end
function s.adjop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local g=Duel.GetMatchingGroup(Era.FemaleFilter,tp,LOCATION_MZONE,0,nil)
	for tc in aux.Next(g) do
		if tc:GetFlagEffect(79610)>0 then
			tc:ResetFlagEffect(79610)
		end
		if tc:GetOwner()==1-tp and tc:GetFlagEffect(id)==0 then
			tc:RegisterFlagEffect(id,RESET_EVENT+RESETS_STANDARD,0,1)
			Era.StealOwnership(tp,tc)
			local e1=Effect.CreateEffect(c)
			e1:SetType(EFFECT_TYPE_SINGLE)
			e1:SetCode(EFFECT_SET_CONTROL)
			e1:SetValue(tp)
			e1:SetReset(RESET_EVENT+RESETS_STANDARD)
			tc:RegisterEffect(e1)
			Era.Trigger(c,"brainwash_alt",tc,0,c)
		end
	end
end
