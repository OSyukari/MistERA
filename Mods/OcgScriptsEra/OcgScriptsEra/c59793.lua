--影魔ワイバーン (Shadow-Fiend Wyvern)
local s,id,o=GetID()
function s.initial_effect(c)
	c:EnableReviveLimit()
	--Cannot be Special Summoned from the Extra Deck except by a card effect
	local e0=Effect.CreateEffect(c)
	e0:SetType(EFFECT_TYPE_SINGLE)
	e0:SetProperty(EFFECT_FLAG_CANNOT_DISABLE+EFFECT_FLAG_UNCOPYABLE)
	e0:SetCode(EFFECT_SPSUMMON_CONDITION)
	e0:SetValue(s.splimit)
	c:RegisterEffect(e0)
	--① If this card becomes Xyz Material: SS 1 Shadow-Fiend Token to opponent's field in Attack Position
	local e1=Effect.CreateEffect(c)
	e1:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_CONTINUOUS)
	e1:SetProperty(EFFECT_FLAG_EVENT_PLAYER)
	e1:SetCode(EVENT_BE_MATERIAL)
	e1:SetCondition(s.tkcon)
	e1:SetOperation(s.tkop)
	c:RegisterEffect(e1)
	--② Banish from GY: arouse 1 non-aroused Beast Knight Atriisade you control until End Phase and add 2 Xyz Materials
	local e2=Effect.CreateEffect(c)
	e2:SetType(EFFECT_TYPE_IGNITION)
	e2:SetRange(LOCATION_GRAVE)
	e2:SetCountLimit(1,id+1)
	e2:SetCost(aux.bfgcost)
	e2:SetTarget(s.artg)
	e2:SetOperation(s.arop)
	c:RegisterEffect(e2)
end
function s.splimit(e,se,sp,st)
	return not e:GetHandler():IsLocation(LOCATION_EXTRA)
end
function s.tkcon(e,tp,eg,ep,ev,re,r,rp)
	return r&REASON_XYZ~=0 and Duel.GetFlagEffect(tp,id)==0
		and Duel.GetLocationCount(1-tp,LOCATION_MZONE)>0
		and Duel.IsPlayerCanSpecialSummonMonster(tp,159793,SET_CENTURION,TYPES_TOKEN_MONSTER,0,0,12,RACE_FIEND,ATTRIBUTE_DARK,POS_FACEUP_ATTACK,1-tp)
end
function s.tkop(e,tp,eg,ep,ev,re,r,rp)
	if Duel.GetFlagEffect(tp,id)>0 then return end
	if not Duel.SelectYesNo(tp,aux.Stringid(id,0)) then return end
	Duel.RegisterFlagEffect(tp,id,RESET_PHASE+PHASE_END,0,1)
	if Duel.GetLocationCount(1-tp,LOCATION_MZONE)<=0 then return end
	if not Duel.IsPlayerCanSpecialSummonMonster(tp,159793,SET_CENTURION,TYPES_TOKEN_MONSTER,0,0,12,RACE_FIEND,ATTRIBUTE_DARK,POS_FACEUP_ATTACK,1-tp) then return end
	local token=Duel.CreateToken(tp,159793)
	Duel.SpecialSummon(token,0,tp,1-tp,false,false,POS_FACEUP_ATTACK)
end
function s.atrifilter(c)
	return c:IsFaceup() and c:IsCode(59794) and not Era.IsAroused(c)
end
function s.artg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(s.atrifilter,tp,LOCATION_MZONE,0,1,nil) end
end
function s.arop(e,tp,eg,ep,ev,re,r,rp)
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_FACEUP)
	local g=Duel.SelectMatchingCard(tp,s.atrifilter,tp,LOCATION_MZONE,0,1,1,nil)
	local tc=g:GetFirst()
	if tc then
		Era.GrantTouch(tc,true)
		Era.SetAroused(tc,e:GetHandler(),RESET_EVENT+RESETS_STANDARD+RESET_PHASE+PHASE_END,true,e:GetHandler())
		Era.AddXyzMaterial(tc,tp,2)
		-- L144–189. Use the selected Atriisade (2132), never the token or its controller.
		Era.Trigger(e:GetHandler(),"revive",tc,0,e:GetHandler(),tp)
	end
end
