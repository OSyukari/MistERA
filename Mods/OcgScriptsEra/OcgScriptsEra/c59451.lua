-- 59451 Princess of the Abyssal Womb (プリンセス・オブ・アビサル・ウーム / 胎獄の孕姫)
local s,id=GetID()
local SET_WOMB_PRISON=SET_WOMB_PRISON or 0xe7e

function s.initial_effect(c)
	-- ① Special Summon from hand (Attack Position)
	local e1=Effect.CreateEffect(c)
	e1:SetType(EFFECT_TYPE_FIELD)
	e1:SetCode(EFFECT_SPSUMMON_PROC)
	e1:SetProperty(EFFECT_FLAG_UNCOPYABLE)
	e1:SetRange(LOCATION_HAND)
	e1:SetCondition(s.spcon)
	e1:SetOperation(s.spop)
	e1:SetValue(POS_FACEUP_ATTACK)
	c:RegisterEffect(e1)
	-- ② Mandatory search when returning from Kantai on designated Standby Phase
	local e2=Effect.CreateEffect(c)
	e2:SetCategory(CATEGORY_TOHAND+CATEGORY_SEARCH)
	e2:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_F)
	e2:SetCode(EVENT_CUSTOM+59451)
	e2:SetCountLimit(1,id)
	e2:SetTarget(s.thtg)
	e2:SetOperation(s.thop)
	c:RegisterEffect(e2)
	-- ③ Discard to Kantai 2 a face-up Female monster or place Guest of the Abyssal Womb
	local e3=Effect.CreateEffect(c)
	e3:SetCategory(CATEGORY_REMOVE+CATEGORY_DRAW)
	e3:SetType(EFFECT_TYPE_IGNITION)
	e3:SetRange(LOCATION_HAND)
	e3:SetCountLimit(1,id+100000)
	e3:SetCost(s.kcost)
	e3:SetTarget(s.ktg)
	e3:SetOperation(s.kop)
	c:RegisterEffect(e3)
end

function s.spcon(e,c)
	if c==nil then return true end
	local tp=c:GetControler()
	return Duel.GetFlagEffect(tp,id+300000)==0 and Era.WombPrison.CanHandSummon(tp)
end
function s.spop(e,tp,eg,ep,ev,re,r,rp,c)
	Duel.RegisterFlagEffect(tp,id+300000,RESET_PHASE+PHASE_END,0,1)
end

function s.thfilter(c)
	return c:IsType(TYPE_MONSTER) and (c:IsSetCard(SET_WOMB_PRISON) or Era.IsFemale(c)) and c:IsAbleToHand()
end
function s.thtg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return true end
	Duel.SetOperationInfo(0,CATEGORY_TOHAND,nil,1,tp,LOCATION_DECK)
end
function s.thop(e,tp,eg,ep,ev,re,r,rp)
	if not Duel.IsExistingMatchingCard(s.thfilter,tp,LOCATION_DECK,0,1,nil) then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_ATOHAND)
	local g=Duel.SelectMatchingCard(tp,s.thfilter,tp,LOCATION_DECK,0,1,1,nil)
	if #g>0 then
		Duel.SendtoHand(g,nil,REASON_EFFECT)
		Duel.ConfirmCards(1-tp,g)
	end
end

function s.rmfilter(c)
	return c:IsFaceup() and Era.IsFemale(c) and c:IsAbleToRemove()
end
function s.kcost(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return e:GetHandler():IsDiscardable() end
	Duel.SendtoGrave(e:GetHandler(),REASON_COST+REASON_DISCARD)
end
function s.ktg(e,tp,eg,ep,ev,re,r,rp,chk)
	local b1=Duel.IsExistingMatchingCard(s.rmfilter,tp,LOCATION_MZONE,0,1,nil)
	local b2=Era.WombPrison.PlayerCanStart(tp)
	if chk==0 then return b1 or b2 end
end
function s.kop(e,tp,eg,ep,ev,re,r,rp)
	local b1=Duel.IsExistingMatchingCard(s.rmfilter,tp,LOCATION_MZONE,0,1,nil)
	local b2=Era.WombPrison.PlayerCanStart(tp)
	if not (b1 or b2) then return end
	local op=0
	if b1 and b2 then
		op=Duel.SelectOption(tp,aux.Stringid(id,0),aux.Stringid(id,1))
	elseif b2 then
		op=1
	end
	local ok=false
	local nonTheme=false
	if op==1 then
		-- Guest of the Abyssal Womb (player target)
		Era.WombPrison.Notify(id,"kiss_player",tp,e:GetHandler(),nil,0)
		ok=Era.WombPrison.StartPlayer(e,tp,2,id)
		nonTheme=true
	else
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_REMOVE)
		local tc=Duel.SelectMatchingCard(tp,s.rmfilter,tp,LOCATION_MZONE,0,1,1,nil):GetFirst()
		if not tc then return end
		nonTheme=not tc:IsSetCard(SET_WOMB_PRISON)
		Era.WombPrison.Notify(id,"kiss_monster",tp,e:GetHandler(),tc,0)
		ok=Era.WombPrison.StartMonster(e,tp,tc,2,id)
	end
	if ok and nonTheme and Duel.IsPlayerCanDraw(tp,1) then
		if Duel.Draw(tp,1,REASON_EFFECT)>0 then
			local dc=Duel.GetOperatedGroup():GetFirst()
			if dc and not dc:IsSetCard(SET_WOMB_PRISON) and not (dc:IsType(TYPE_MONSTER) and Era.IsFemale(dc)) then
				Duel.ConfirmCards(1-tp,dc)
				Duel.SendtoGrave(dc,REASON_EFFECT)
			end
		end
	end
end
