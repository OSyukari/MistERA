--79620 隷属の蜜壺 (Submissive Honey Pot)
local s,id=GetID()
function s.initial_effect(c)
	--① OPT: Target 1 female monster you control & 1 male monster opponent controls -> random outcome:
	--   take control of the male / destroy the male & buff your female by its original ATK / opponent takes control of your female
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,0))
	e1:SetCategory(CATEGORY_CONTROL+CATEGORY_DESTROY+CATEGORY_ATKCHANGE)
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetProperty(EFFECT_FLAG_CARD_TARGET)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetCountLimit(1,id+EFFECT_COUNT_CODE_OATH)
	e1:SetTarget(s.target)
	e1:SetOperation(s.activate)
	c:RegisterEffect(e1)
end

function s.target(e,tp,eg,ep,ev,re,r,rp,chk,chkc)
	if chkc then return false end
	if chk==0 then return Duel.IsExistingTarget(Era.FemaleFilter,tp,LOCATION_MZONE,0,1,nil)
		and Duel.IsExistingTarget(Era.MaleFilter,tp,0,LOCATION_MZONE,1,nil) end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TARGET)
	local g1=Duel.SelectTarget(tp,Era.FemaleFilter,tp,LOCATION_MZONE,0,1,1,nil)
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TARGET)
	local g2=Duel.SelectTarget(tp,Era.MaleFilter,tp,0,LOCATION_MZONE,1,1,nil)
	e:SetLabelObject(g1:GetFirst())
end
function s.activate(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local g=Duel.GetChainInfo(0,CHAININFO_TARGET_CARDS)
	local fc=e:GetLabelObject()
	local mc=g:GetFirst()==fc and g:GetNext() or g:GetFirst()
	if not (fc and fc:IsRelateToEffect(e) and fc:IsFaceup() and mc and mc:IsRelateToEffect(e) and mc:IsFaceup()) then return end
	Era.Trigger(c,"honeypot",fc,0,mc)
	local roll=Duel.GetRandomNumber(0,9)
	if roll<=4 then
		Duel.GetControl(mc,tp)
	elseif roll<=8 then
		local atk=math.max(0,mc:GetBaseAttack())
		if Duel.Destroy(mc,REASON_EFFECT)>0 and atk>0 then
			local e1=Effect.CreateEffect(c)
			e1:SetType(EFFECT_TYPE_SINGLE)
			e1:SetCode(EFFECT_UPDATE_ATTACK)
			e1:SetValue(atk)
			e1:SetReset(RESET_EVENT+RESETS_STANDARD)
			fc:RegisterEffect(e1)
		end
	else
		Duel.GetControl(fc,1-tp)
	end
end
