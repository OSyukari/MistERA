-- 59455 Mother Within the Abyssal Womb (マザー・ウィズイン・アビサル・ウーム / 胎獄の内なる母神)
local s,id=GetID()
local SET_WOMB_PRISON=SET_WOMB_PRISON or 0xe7e

function s.initial_effect(c)
	c:EnableReviveLimit()
	aux.AddLinkProcedure(c,nil,2,2,s.lcheck)
	-- Material check: record age (1/2/3 for original Level 2/4/6)
	local e0=Effect.CreateEffect(c)
	e0:SetType(EFFECT_TYPE_SINGLE)
	e0:SetCode(EFFECT_MATERIAL_CHECK)
	e0:SetValue(s.matcheck)
	c:RegisterEffect(e0)
	-- ① ATK boost = original Level x 250 (= age x 500)
	local e1=Effect.CreateEffect(c)
	e1:SetType(EFFECT_TYPE_SINGLE)
	e1:SetProperty(EFFECT_FLAG_SINGLE_RANGE)
	e1:SetRange(LOCATION_MZONE)
	e1:SetCode(EFFECT_UPDATE_ATTACK)
	e1:SetLabelObject(e0)
	e1:SetValue(s.atkval)
	c:RegisterEffect(e1)
	-- ② Link Summon tiered effects (age 1+: search/recover, 2+: banish opp card, 3: draw 1)
	local e2=Effect.CreateEffect(c)
	e2:SetCategory(CATEGORY_TOHAND+CATEGORY_SEARCH+CATEGORY_REMOVE+CATEGORY_DRAW)
	e2:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_O)
	e2:SetProperty(EFFECT_FLAG_DELAY)
	e2:SetCode(EVENT_SPSUMMON_SUCCESS)
	e2:SetLabelObject(e0)
	e2:SetCondition(s.effcon)
	e2:SetTarget(s.efftg)
	e2:SetOperation(s.effop)
	c:RegisterEffect(e2)
	-- ③ Temporarily banish 1 other face-up Female monster (Kantai 2 -> Weaned Aberration)
	local e3=Effect.CreateEffect(c)
	e3:SetCategory(CATEGORY_REMOVE)
	e3:SetType(EFFECT_TYPE_IGNITION)
	e3:SetRange(LOCATION_MZONE)
	e3:SetCountLimit(1,id+200000)
	e3:SetTarget(s.rmtg)
	e3:SetOperation(s.rmop)
	c:RegisterEffect(e3)
end

function s.m1(c)
	return c:IsLinkCode(159450,159451,159452)
end
function s.m2(c)
	return Era.IsFemale(c)
end
function s.lcheck(g,lc,sumtype,tp)
	return g:IsExists(s.m1,1,nil) and g:IsExists(s.m2,1,nil)
end

function s.matcheck(e,c)
	local g=c:GetMaterial()
	local age=0
	for mc in aux.Next(g) do
		if mc:IsLinkCode(159450,159451,159452) then
			local a=Era.WombPrison.AgeFromCode(mc:GetOriginalCode())
			if a==0 and mc:GetOriginalLevel()>0 then a=math.floor(mc:GetOriginalLevel()/2) end
			if a>age then age=a end
		end
	end
	e:SetLabel(age)
end

function s.atkval(e,c)
	return e:GetLabelObject():GetLabel()*500
end

function s.thfilter(c)
	return c:IsSetCard(SET_WOMB_PRISON) and c:IsAbleToHand()
end
function s.effcon(e,tp,eg,ep,ev,re,r,rp)
	return e:GetHandler():IsSummonType(SUMMON_TYPE_LINK) and e:GetLabelObject():GetLabel()>0
end
function s.efftg(e,tp,eg,ep,ev,re,r,rp,chk)
	local age=e:GetLabelObject():GetLabel()
	if chk==0 then
		local b1=Duel.IsExistingMatchingCard(s.thfilter,tp,LOCATION_DECK+LOCATION_GRAVE,0,1,nil)
		local b2=age>=2 and Duel.IsExistingMatchingCard(Card.IsAbleToRemove,tp,0,LOCATION_ONFIELD,1,nil)
		local b3=age>=3 and Duel.IsPlayerCanDraw(tp,1)
		return b1 or b2 or b3
	end
end
function s.effop(e,tp,eg,ep,ev,re,r,rp)
	local age=e:GetLabelObject():GetLabel()
	if age>=1 and Duel.IsExistingMatchingCard(s.thfilter,tp,LOCATION_DECK+LOCATION_GRAVE,0,1,nil) then
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_ATOHAND)
		local g=Duel.SelectMatchingCard(tp,s.thfilter,tp,LOCATION_DECK+LOCATION_GRAVE,0,1,1,nil)
		if #g>0 then
			Duel.SendtoHand(g,nil,REASON_EFFECT)
			Duel.ConfirmCards(1-tp,g)
		end
	end
	if age>=2 and Duel.IsExistingMatchingCard(Card.IsAbleToRemove,tp,0,LOCATION_ONFIELD,1,nil) then
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_REMOVE)
		local g=Duel.SelectMatchingCard(tp,Card.IsAbleToRemove,tp,0,LOCATION_ONFIELD,1,1,nil)
		if #g>0 then
			Duel.Remove(g,POS_FACEUP,REASON_EFFECT)
		end
	end
	if age>=3 and Duel.IsPlayerCanDraw(tp,1) then
		Duel.Draw(tp,1,REASON_EFFECT)
	end
end

function s.rmfilter(c)
	return c:IsFaceup() and Era.IsFemale(c) and c:IsAbleToRemove()
end
function s.rmtg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(s.rmfilter,tp,LOCATION_MZONE,0,1,e:GetHandler()) end
	Duel.SetOperationInfo(0,CATEGORY_REMOVE,nil,1,tp,LOCATION_MZONE)
end
function s.rmop(e,tp,eg,ep,ev,re,r,rp)
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_REMOVE)
	local tc=Duel.SelectMatchingCard(tp,s.rmfilter,tp,LOCATION_MZONE,0,1,1,e:GetHandler()):GetFirst()
	if tc then
		Era.WombPrison.StartMonster(e,tp,tc,2,id)
	end
end
